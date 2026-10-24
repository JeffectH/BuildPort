using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets.Steam;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Targets;

public sealed class SteamTarget : ITarget
{
    private readonly ISteamStaleProcessTerminator _staleProcessTerminator;

    public SteamTarget()
        : this(new SteamStaleProcessTerminator())
    {
    }

    public SteamTarget(ISteamStaleProcessTerminator staleProcessTerminator)
    {
        _staleProcessTerminator = staleProcessTerminator;
    }

    public string Type => "steam";

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        SteamSettings settings;
        try
        {
            settings = SteamSettings.Parse(context);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(name, ex.Message);
        }

        var artifactError = ValidateArtifact(context, name);
        if (artifactError is not null)
        {
            return PreflightResult.Failed(name, artifactError);
        }

        var (prepared, error) = await PrepareAsync(context, settings, name, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return PreflightResult.Failed(name, error);
        }

        var artifact = context.Artifact!;
        var details = new List<string>
        {
            $"app_id: {settings.AppId}",
            $"depot_id: {settings.DepotId}",
            settings.Branch is null
                ? "branch: (none - build will upload but will not be set live)"
                : $"branch: {settings.Branch}",
            $"artifact size: {artifact.SizeBytes} bytes",
            $"steamcmd: {prepared!.SteamCmdPath}",
        };

        return PreflightResult.Ok(name, [.. details]);
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        SteamSettings settings;
        try
        {
            settings = SteamSettings.Parse(context);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        var artifactError = ValidateArtifact(context, name);
        if (artifactError is not null)
        {
            return TargetResult.Failure(name, artifactError);
        }

        var (prepared, error) = await PrepareAsync(context, settings, name, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return TargetResult.Failure(name, error);
        }

        var run = prepared!;
        var vdfText = SteamBuildScriptGenerator.Generate(run.Script);
        var redactedCommandLine =
            $"steamcmd +login {run.UsernameDisplay} +run_app_build <script.vdf> +quit";

        if (context.DryRun)
        {
            context.Logger.Info(
                $"[dry run] steam '{name}': would run `{redactedCommandLine}` (cwd: " +
                $"{Path.GetDirectoryName(run.SteamCmdPath)}) using the generated build script below.");
            context.Logger.Info($"[dry run] steam '{name}': generated build script:\n{vdfText}");
            return TargetResult.Success(name, "Dry run: would upload the build to Steam.");
        }

        var killedProcessIds = _staleProcessTerminator.TerminateMatching(run.SteamCmdPath);
        foreach (var pid in killedProcessIds)
        {
            context.Logger.Info($"steam '{name}': stopped stale steamcmd process (PID {pid}) holding the same executable.");
        }

        var scriptPath = Path.Combine(
            context.WorkDirectory, $"buildport-steam-{Sanitize(name)}-{Guid.NewGuid():N}.vdf");

        try
        {
            await File.WriteAllTextAsync(scriptPath, vdfText, cancellationToken).ConfigureAwait(false);

            using var abortSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var interaction = new SteamCmdInteraction(
                name, run.Password, context.Prompt, context.Progress, context.Logger, abortSource);

            var spec = new ProcessSpec
            {
                FileName = run.SteamCmdPath,
                Arguments = ["+login", run.Username, "+run_app_build", scriptPath, "+quit"],
                WorkingDirectory = Path.GetDirectoryName(run.SteamCmdPath),
                RedirectStandardInput = true,
            };

            ProcessResult result;
            try
            {
                result = await context.Processes.RunAsync(spec, interaction.HandleLineAsync, abortSource.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (interaction.FailureMessage is not null)
            {
                return TargetResult.Failure(name, interaction.FailureMessage);
            }

            if (interaction.FailureMessage is not null)
            {
                return TargetResult.Failure(name, interaction.FailureMessage);
            }

            var outcome = SteamCmdOutputAnalyzer.Analyze(result.ExitCode, result.OutputLines);
            if (!outcome.Succeeded)
            {
                var detail = outcome.ErrorDetail is null
                    ? $"steamcmd exited with code {result.ExitCode}."
                    : $"steamcmd reported an error: {outcome.ErrorDetail} (exit code {result.ExitCode}).";
                return TargetResult.Failure(name, $"Steam upload failed. {detail}");
            }

            var message = outcome.BuildId is null
                ? "Steam upload finished successfully."
                : $"Steam upload finished successfully. BuildID {outcome.BuildId}.";
            return TargetResult.Success(name, message);
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
    }

    private static string? ValidateArtifact(TargetContext context, string targetName)
    {
        if (context.Artifact is null)
        {
            return $"Target '{targetName}' needs an artifact, but none is configured. Add 'artifact: <name>' to this target.";
        }

        if (context.Artifact.Kind != ArtifactKind.Directory)
        {
            return $"Target '{targetName}' publishes to Steam, which takes the whole build FOLDER, but artifact " +
                   $"'{context.Artifact.Name}' is {(context.Artifact.Kind == ArtifactKind.Zip ? "a zip" : "a single file")}. " +
                   "Point it at a 'directory' artifact instead.";
        }

        if (!Directory.Exists(context.Artifact.Path))
        {
            return $"Target '{targetName}': build folder '{context.Artifact.Path}' does not exist.";
        }

        if (!Directory.EnumerateFiles(context.Artifact.Path, "*", SearchOption.AllDirectories).Any())
        {
            return $"Target '{targetName}': build folder '{context.Artifact.Path}' is empty. Steam needs at least one file to upload.";
        }

        return null;
    }

    private static async Task<(SteamPreparedRun? Prepared, string? Error)> PrepareAsync(
        TargetContext context, SteamSettings settings, string targetName, CancellationToken cancellationToken)
    {
        var (username, usernameDisplay, usernameError) =
            await ResolveUsernameAsync(context, settings.UsernameRaw, cancellationToken).ConfigureAwait(false);
        if (usernameError is not null)
        {
            return (null, usernameError);
        }

        string? password = null;
        if (settings.PasswordRef is not null)
        {
            password = await context.Secrets.ResolveAsync(settings.PasswordRef, cancellationToken).ConfigureAwait(false);
            if (password is null)
            {
                return (null, $"Target '{targetName}': secret '{settings.PasswordRef}' for 'credentials.password' " +
                              "is not set. Configure it in the OS keystore or the referenced environment variable.");
            }
        }

        var steamCmdPath = await ResolveSteamCmdPathAsync(context, settings, targetName, cancellationToken).ConfigureAwait(false);
        if (steamCmdPath.Error is not null)
        {
            return (null, steamCmdPath.Error);
        }

        string description;
        try
        {
            var renderer = TemplateRenderer.ForTarget(context.Manifest.Version, context.Manifest.Game, targetName);
            description = renderer.Render(settings.DescriptionTemplate);
        }
        catch (FormatException ex)
        {
            return (null, $"Target '{targetName}': {ex.Message}");
        }

        var buildOutput = Path.Combine(context.WorkDirectory, "steam-build-output", Sanitize(targetName));
        Directory.CreateDirectory(buildOutput);

        var script = new SteamBuildScript
        {
            AppId = settings.AppId,
            DepotId = settings.DepotId,
            Description = description,
            ContentRoot = Path.GetFullPath(context.Artifact!.Path),
            BuildOutput = buildOutput,
            Branch = settings.Branch,
            FileExclusions = settings.FileExclusions,
        };

        return (new SteamPreparedRun(username, usernameDisplay, password, steamCmdPath.Path!, script), null);
    }

    private static async Task<(string? Path, string? Error)> ResolveSteamCmdPathAsync(
        TargetContext context, SteamSettings settings, string targetName, CancellationToken cancellationToken)
    {
        if (settings.SteamCmdPathOverride is not null)
        {
            var full = context.ResolvePath(settings.SteamCmdPathOverride);
            return File.Exists(full)
                ? (full, null)
                : (null, $"Target '{targetName}': 'steamcmd_path' points to '{full}', which does not exist. Fix " +
                         "the path, or remove the override so BuildPort resolves steamcmd from its tool registry.");
        }

        var installed = await context.Tools.IsInstalledAsync(ToolRegistry.SteamCmd, cancellationToken).ConfigureAwait(false);
        if (!installed)
        {
            return (null, $"Target '{targetName}': steamcmd was not found. {ToolRegistry.SteamCmdDefinition.ManualInstallHint}");
        }

        var path = await context.Tools.GetToolPathAsync(ToolRegistry.SteamCmd, cancellationToken).ConfigureAwait(false);
        return (path, null);
    }

    private static async Task<(string Username, string Display, string? Error)> ResolveUsernameAsync(
        TargetContext context, string raw, CancellationToken cancellationToken)
    {
        if (SecretRef.TryParse(raw, out var secretRef, out _))
        {
            var resolved = await context.Secrets.ResolveAsync(secretRef!, cancellationToken).ConfigureAwait(false);
            if (resolved is null)
            {
                return (string.Empty, string.Empty,
                    $"Target '{context.Definition.Name}': secret '{secretRef}' for 'credentials.username' is not " +
                    "set. Configure it in the OS keystore or the referenced environment variable.");
            }

            return (resolved, SecretRedactor.Placeholder, null);
        }

        return (raw, raw, null);
    }

    private static string Sanitize(string value) => TemplateRenderer.SanitizeFileName(value);
}
