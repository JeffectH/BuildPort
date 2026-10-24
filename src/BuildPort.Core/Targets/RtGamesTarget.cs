using System.Text.RegularExpressions;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Targets;

public sealed class RtGamesTarget : ITarget
{
    private static readonly Regex UpdateLinkRegex = new(
        @"Download new version of Buildtool from the link:\s*(?<uri>https://\S+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PassedRegex = new(
        @"\[INFO\]\s+Build upload:\s+PASSED", RegexOptions.Compiled);

    private static readonly Regex FailedRegex = new(
        @"\[INFO\]\s+Build upload:\s+FAILED", RegexOptions.Compiled);

    private static readonly Regex UpdateUrlLineRegex = new(
        @"^\s*updateUrl\s*=\s*(?<url>\S+)\s*$", RegexOptions.Compiled);

    public string Type => "rtgames";

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        RtGamesSettings settings;
        try
        {
            settings = RtGamesSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(name, ex.Message);
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var details = new List<string>();

        var buildPath = ValidateBuildFolder(context, errors, details);

        var token = await context.Secrets.ResolveAsync(settings.TokenRef, cancellationToken).ConfigureAwait(false);
        ValidateToken(name, settings.TokenRef, token, errors);

        if (buildPath is not null)
        {
            ValidateArtifactsDirectory(context, settings, buildPath, errors, warnings, details);
        }

        string? buildToolPath = null;
        try
        {
            buildToolPath = await ResolveBuildToolPathAsync(context, settings, cancellationToken).ConfigureAwait(false);
            details.Add($"buildtool: {buildToolPath}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException)
        {
            errors.Add(ex.Message);
        }

        if (buildToolPath is not null)
        {
            if (TryGetExpectedUpdateHost(buildToolPath, out var expectedHost, out var hostError))
            {
                details.Add($"buildtool.ini update host: {expectedHost}");
            }
            else
            {
                warnings.Add(
                    $"Target '{name}': {hostError} A self-update link in buildtool.exe's output will not be " +
                    "shown as a recommendation.");
            }
        }

        details.Add($"locale: {settings.Locale}");

        return errors.Count == 0
            ? new PreflightResult { TargetName = name, Warnings = warnings, Details = details }
            : new PreflightResult { TargetName = name, Errors = errors, Warnings = warnings, Details = details };
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        RtGamesSettings settings;
        try
        {
            settings = RtGamesSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        var buildFailure = CheckBuildFolder(context, out var buildPath);
        if (buildFailure is not null)
        {
            return TargetResult.Failure(name, buildFailure);
        }

        var token = await context.Secrets.ResolveAsync(settings.TokenRef, cancellationToken).ConfigureAwait(false);
        var tokenErrors = new List<string>();
        ValidateToken(name, settings.TokenRef, token, tokenErrors);
        if (tokenErrors.Count > 0)
        {
            return TargetResult.Failure(name, string.Join(" ", tokenErrors));
        }

        var artifactsDirectory = ResolveArtifactsDirectory(context, settings);

        if (IsSameOrInsideBuildFolder(artifactsDirectory, buildPath!))
        {
            return TargetResult.Failure(name, ArtifactsInsideBuildFolderMessage(name, artifactsDirectory, buildPath!));
        }

        string buildToolPath;
        try
        {
            buildToolPath = await ResolveBuildToolPathAsync(context, settings, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        var buildToolDirectory = Path.GetDirectoryName(buildToolPath);
        if (string.IsNullOrEmpty(buildToolDirectory))
        {
            return TargetResult.Failure(
                name, $"Could not determine buildtool.exe's own directory from '{buildToolPath}'.");
        }

        var arguments = new List<string>
        {
            "--src", buildPath!, "--build", artifactsDirectory, "--token", token!,
            "--locale", settings.Locale, "--log", "verbose",
        };
        var redactedArguments = new List<string>
        {
            "--src", buildPath!, "--build", artifactsDirectory, "--token", SecretRedactor.Placeholder,
            "--locale", settings.Locale, "--log", "verbose",
        };

        var redactedCommandLine = FormatCommandLine(buildToolPath, redactedArguments);

        if (context.DryRun)
        {
            context.Logger.Info($"[dry run] rtgames '{name}': would run `{redactedCommandLine}` (cwd: {buildToolDirectory}).");
            return TargetResult.Success(name, "Dry run: would upload the build folder to RTGames with buildtool.exe.");
        }

        Directory.CreateDirectory(artifactsDirectory);

        context.Logger.Info($"rtgames '{name}': running `{redactedCommandLine}` (cwd: {buildToolDirectory}).");

        var spec = new ProcessSpec
        {
            FileName = buildToolPath,
            Arguments = arguments,
            WorkingDirectory = buildToolDirectory,
        };

        ProcessResult result;
        try
        {
            result = await context.Processes.RunAsync(spec, onLine: null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return TargetResult.Failure(name, $"Could not start '{buildToolPath}': {ex.Message}");
        }

        return EvaluateResult(name, buildToolPath, result, context);
    }

    private static TargetResult EvaluateResult(string name, string buildToolPath, ProcessResult result, TargetContext context)
    {
        var combinedOutput = string.Join('\n', result.OutputLines);

        var updateUri = ExtractUpdateUri(combinedOutput);
        if (updateUri is not null)
        {
            if (TryGetExpectedUpdateHost(buildToolPath, out var expectedHost, out _) &&
                string.Equals(updateUri.Host, expectedHost, StringComparison.OrdinalIgnoreCase))
            {
                return TargetResult.Failure(
                    name,
                    $"buildtool.exe reports a new version is available: {updateUri.AbsoluteUri}. Download and " +
                    "install it yourself from the official partner cabinet, then run the release again. " +
                    "BuildPort never downloads or installs a buildtool update on its own.");
            }

            return TargetResult.Failure(
                name,
                "buildtool.exe printed a self-update link, but its host could not be confirmed against the " +
                "official 'updateUrl' from buildtool.ini. Treating it as suspicious and not showing it as a " +
                "recommendation - check the raw upload output yourself before following any update link.");
        }

        if (FailedRegex.IsMatch(combinedOutput))
        {
            return TargetResult.Failure(
                name, "buildtool.exe reported 'Build upload: FAILED'. Check the [ERROR] lines above for the reason.");
        }

        if (PassedRegex.IsMatch(combinedOutput))
        {
            if (result.ExitCode != 0)
            {
                context.Logger.Warning(
                    $"rtgames '{name}': buildtool.exe reported 'Build upload: PASSED' but exited with code " +
                    $"{result.ExitCode}. Trusting the reported upload status over the exit code.");
            }

            return TargetResult.Success(name, "buildtool.exe reported 'Build upload: PASSED'.");
        }

        return TargetResult.Failure(
            name,
            $"buildtool.exe exited with code {result.ExitCode}, but its output contained neither " +
            "'Build upload: PASSED' nor 'Build upload: FAILED'. Treating the upload as unconfirmed - check the " +
            "partner cabinet before retrying.");
    }

    private static string? ValidateBuildFolder(TargetContext context, List<string> errors, List<string> details)
    {
        var name = context.Definition.Name;

        if (context.Artifact is null)
        {
            errors.Add(MissingArtifactMessage(name));
            return null;
        }

        if (context.Artifact.Kind != ArtifactKind.Directory)
        {
            errors.Add(NotADirectoryMessage(name, context.Artifact));
            return null;
        }

        var buildPath = Path.GetFullPath(context.Artifact.Path);

        if (!Directory.Exists(buildPath))
        {
            errors.Add($"Build folder '{buildPath}' does not exist.");
            return null;
        }

        if (!Directory.EnumerateFileSystemEntries(buildPath).Any())
        {
            errors.Add($"Build folder '{buildPath}' is empty.");
            return null;
        }

        details.Add($"build folder: {buildPath}");
        return buildPath;
    }

    private static string? CheckBuildFolder(TargetContext context, out string? buildPath)
    {
        buildPath = null;
        var name = context.Definition.Name;

        if (context.Artifact is null)
        {
            return MissingArtifactMessage(name);
        }

        if (context.Artifact.Kind != ArtifactKind.Directory)
        {
            return NotADirectoryMessage(name, context.Artifact);
        }

        var path = Path.GetFullPath(context.Artifact.Path);
        if (!Directory.Exists(path))
        {
            return $"Build folder '{path}' does not exist.";
        }

        if (!Directory.EnumerateFileSystemEntries(path).Any())
        {
            return $"Build folder '{path}' is empty.";
        }

        buildPath = path;
        return null;
    }

    private static void ValidateToken(string targetName, SecretRef tokenRef, string? token, List<string> errors)
    {
        if (string.IsNullOrEmpty(token))
        {
            errors.Add(MissingSecretMessage(targetName, tokenRef));
            return;
        }

        if (ContainsWhitespaceOrQuote(token))
        {
            errors.Add(
                $"Target '{targetName}': the token resolved from '{tokenRef}' contains a space or a quote. " +
                "buildtool.exe cannot parse it as a single argument - copy the token again without extra characters.");
        }
    }

    private static void ValidateArtifactsDirectory(
        TargetContext context, RtGamesSettings settings, string buildPath, List<string> errors, List<string> warnings, List<string> details)
    {
        var artifactsDirectory = ResolveArtifactsDirectory(context, settings);

        if (IsSameOrInsideBuildFolder(artifactsDirectory, buildPath))
        {
            errors.Add(ArtifactsInsideBuildFolderMessage(context.Definition.Name, artifactsDirectory, buildPath));
            return;
        }

        details.Add($"artifacts directory: {artifactsDirectory}");

        if (Directory.Exists(artifactsDirectory) && Directory.EnumerateFileSystemEntries(artifactsDirectory).Any())
        {
            warnings.Add(
                $"Artifacts directory '{artifactsDirectory}' is not empty. This looks like the continuation of " +
                "an interrupted upload; buildtool.exe will resume it rather than start a fresh one.");
        }
    }

    private static string ArtifactsInsideBuildFolderMessage(string targetName, string artifactsDirectory, string buildPath)
        => $"Target '{targetName}': artifacts_dir '{artifactsDirectory}' is the build folder or lives inside " +
           $"it. buildtool.exe would then upload its own service files as part of the build. Point " +
           $"'artifacts_dir' at a folder outside '{buildPath}'.";

    private static string MissingArtifactMessage(string targetName)
        => $"Target '{targetName}' needs an artifact, but none is configured. Add 'artifact: <name>' pointing " +
           "at a Directory artifact - RTGames' buildtool.exe uploads a build folder.";

    private static string NotADirectoryMessage(string targetName, ResolvedArtifact artifact)
        => $"Target '{targetName}' publishes an RTGames build folder, but artifact '{artifact.Name}' is a " +
           $"'{artifact.Kind}'. Point it at a Directory artifact instead of a packaged file.";

    private static string MissingSecretMessage(string targetName, SecretRef tokenRef)
        => $"Target '{targetName}': secret '{tokenRef}' is not set. Configure it in the OS keystore or the " +
           "referenced environment variable.";

    private static bool ContainsWhitespaceOrQuote(string token) => token.Any(char.IsWhiteSpace) || token.Contains('"');

    private static string ResolveArtifactsDirectory(TargetContext context, RtGamesSettings settings)
    {
        if (settings.ArtifactsDir is not null)
        {
            return context.ResolvePath(settings.ArtifactsDir);
        }

        return Path.Combine(context.ManifestDirectory, ".buildport", "rtgames", context.Definition.Name);
    }

    private static bool IsSameOrInsideBuildFolder(string artifactsDirectory, string buildPath)
    {
        var normalizedArtifacts = NormalizeDirectory(artifactsDirectory);
        var normalizedBuild = NormalizeDirectory(buildPath);

        if (string.Equals(normalizedArtifacts, normalizedBuild, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return (normalizedArtifacts + Path.DirectorySeparatorChar)
            .StartsWith(normalizedBuild + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeDirectory(string path)
        => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static async Task<string> ResolveBuildToolPathAsync(
        TargetContext context, RtGamesSettings settings, CancellationToken cancellationToken)
    {
        if (settings.BuildToolPathOverride is not null)
        {
            var overridePath = context.ResolvePath(settings.BuildToolPathOverride);
            if (!File.Exists(overridePath))
            {
                throw new FileNotFoundException(
                    $"Target '{context.Definition.Name}': 'buildtool_path' points at '{overridePath}', which " +
                    "does not exist. Fix the setting, or remove it so BuildPort resolves buildtool itself.",
                    overridePath);
            }

            return overridePath;
        }

        return await context.Tools.GetToolPathAsync(ToolRegistry.BuildTool, cancellationToken).ConfigureAwait(false);
    }

    private static bool TryGetExpectedUpdateHost(string buildToolPath, out string? host, out string? error)
    {
        host = null;

        var directory = Path.GetDirectoryName(Path.GetFullPath(buildToolPath));
        if (string.IsNullOrEmpty(directory))
        {
            error = $"Could not determine buildtool.exe's own directory from '{buildToolPath}'.";
            return false;
        }

        var iniPath = Path.Combine(directory, "buildtool.ini");
        if (!File.Exists(iniPath))
        {
            error = $"'{iniPath}' does not exist next to buildtool.exe.";
            return false;
        }

        string? updateUrlText = null;
        foreach (var line in File.ReadLines(iniPath))
        {
            var match = UpdateUrlLineRegex.Match(line);
            if (match.Success)
            {
                updateUrlText = match.Groups["url"].Value;
                break;
            }
        }

        if (updateUrlText is null)
        {
            error = $"'{iniPath}' has no 'updateUrl' entry.";
            return false;
        }

        if (!Uri.TryCreate(updateUrlText, UriKind.Absolute, out var updateUri) ||
            updateUri.Scheme != Uri.UriSchemeHttps)
        {
            error = $"'{iniPath}' has an 'updateUrl' of '{updateUrlText}', which is not an HTTPS URL.";
            return false;
        }

        host = updateUri.Host;
        error = null;
        return true;
    }

    private static Uri? ExtractUpdateUri(string output)
    {
        var match = UpdateLinkRegex.Match(output);
        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups["uri"].Value.TrimEnd('.', ',', ';', ')', ']');
        return Uri.TryCreate(raw, UriKind.Absolute, out var uri) ? uri : null;
    }

    private static string FormatCommandLine(string executablePath, IReadOnlyList<string> arguments)
        => $"{QuoteIfNeeded(executablePath)} {string.Join(' ', arguments.Select(QuoteIfNeeded))}";

    private static string QuoteIfNeeded(string value)
        => value.Length == 0 || value.Contains(' ') ? $"\"{value}\"" : value;

    private sealed record RtGamesSettings
    {
        public required SecretRef TokenRef { get; init; }

        public string? ArtifactsDir { get; init; }

        public required string Locale { get; init; }

        public string? BuildToolPathOverride { get; init; }

        public static RtGamesSettings Parse(TargetDefinition definition)
        {
            var settings = new TargetSettings(definition);

            return new RtGamesSettings
            {
                TokenRef = settings.GetRequiredSecretRef("token"),
                ArtifactsDir = settings.GetStringOrDefault("artifacts_dir"),
                Locale = settings.GetStringOrDefault("locale") ?? "russian",
                BuildToolPathOverride = settings.GetStringOrDefault("buildtool_path"),
            };
        }
    }
}
