using System.Globalization;
using System.Text.RegularExpressions;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;

namespace BuildPort.Core.Targets;

/// <summary>
/// Runs an arbitrary external command as a publishing step. This is the escape hatch for a
/// platform BuildPort has no dedicated target for (itch.io's butler, a RuStore CLI, an in-house
/// upload script): wiring it up is a manifest entry, not a new C# target.
/// </summary>
public sealed class ExecTarget : ITarget
{
    public string Type => "exec";

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        ExecSettings settings;
        try
        {
            settings = ExecSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(name, ex.Message);
        }

        var errors = new List<string>();

        var executablePath = ResolveExecutable(settings.Command);
        if (executablePath is null)
        {
            errors.Add(
                $"Target '{name}': command '{settings.Command}' was not found. It must be a path to an " +
                "existing file (absolute, or relative to BuildPort's working directory) or a name resolvable " +
                "on PATH. Install the tool, or fix the 'command' setting.");
        }

        var (rendered, renderErrors) = await RenderAsync(context, settings, cancellationToken).ConfigureAwait(false);
        errors.AddRange(renderErrors);

        if (errors.Count > 0)
        {
            return PreflightResult.Failed(name, [.. errors]);
        }

        var details = new List<string> { $"command: {executablePath}" };
        if (rendered!.WorkingDirectory is not null)
        {
            details.Add($"working directory: {rendered.WorkingDirectory}");
        }

        if (settings.SuccessOutputRegex is not null)
        {
            details.Add($"requires output matching: {settings.SuccessOutputRegex}");
        }

        return PreflightResult.Ok(name, [.. details]);
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        ExecSettings settings;
        try
        {
            settings = ExecSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        var (rendered, renderErrors) = await RenderAsync(context, settings, cancellationToken).ConfigureAwait(false);
        if (renderErrors.Count > 0)
        {
            return TargetResult.Failure(name, string.Join(" ", renderErrors));
        }

        var redactedCommandLine = FormatCommandLine(settings.Command, rendered!.RedactedArgs);
        var workingDirSuffix = rendered.WorkingDirectory is null ? string.Empty : $" in '{rendered.WorkingDirectory}'";
        var envSuffix = rendered.RedactedEnvironment.Count == 0
            ? string.Empty
            : $" with env {{{string.Join(", ", rendered.RedactedEnvironment.Select(kv => $"{kv.Key}={kv.Value}"))}}}";

        if (context.DryRun)
        {
            context.Logger.Info($"[dry run] exec '{name}': would run `{redactedCommandLine}`{workingDirSuffix}{envSuffix}.");
            return TargetResult.Success(name, $"Dry run: would run '{settings.Command}'.");
        }

        context.Logger.Info($"exec '{name}': running `{redactedCommandLine}`{workingDirSuffix}{envSuffix}.");

        var spec = new ProcessSpec
        {
            FileName = settings.Command,
            Arguments = rendered.Args,
            WorkingDirectory = rendered.WorkingDirectory,
            Environment = rendered.Environment,
        };

        ProcessResult result;
        try
        {
            result = await context.Processes.RunAsync(spec, onLine: null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return TargetResult.Failure(name, $"Could not start '{settings.Command}': {ex.Message}");
        }

        if (!result.Succeeded)
        {
            return TargetResult.Failure(name, $"'{settings.Command}' exited with code {result.ExitCode}.");
        }

        if (settings.SuccessOutputRegex is not null)
        {
            var combinedOutput = string.Join('\n', result.OutputLines);
            if (!settings.SuccessOutputRegex.IsMatch(combinedOutput))
            {
                // Some vendor CLIs (observed in the wild) exit 0 even when the upload itself
                // failed server-side, and only say so in their own output. success_output exists
                // for exactly this - a zero exit code alone must not be trusted for those tools.
                return TargetResult.Failure(
                    name,
                    $"'{settings.Command}' exited with code 0, but its output did not match the required " +
                    $"pattern '{settings.SuccessOutputRegex}'. Treating this as a failed publish.");
            }
        }

        return TargetResult.Success(name, $"'{settings.Command}' completed successfully.");
    }

    /// <summary>
    /// Renders every templated setting (args, working_dir, env values) in one pass, resolving
    /// whole-value secret references along the way. Collects every problem instead of stopping
    /// at the first one, so a manifest with two typo'd placeholders gets both flagged in a single
    /// preflight run rather than one fix-and-rerun cycle per mistake.
    /// </summary>
    private static async Task<(RenderedCommand? Command, List<string> Errors)> RenderAsync(
        TargetContext context, ExecSettings settings, CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var renderer = BuildRenderer(context);

        var args = new List<string>();
        var redactedArgs = new List<string>();
        foreach (var template in settings.ArgTemplates)
        {
            var (value, redacted, error) = await RenderValueAsync(context, renderer, template, cancellationToken).ConfigureAwait(false);
            if (error is not null)
            {
                errors.Add(error);
                continue;
            }

            args.Add(value!);
            redactedArgs.Add(redacted!);
        }

        string? workingDirectory = null;
        if (settings.WorkingDirTemplate is not null)
        {
            var (value, _, error) = await RenderValueAsync(context, renderer, settings.WorkingDirTemplate, cancellationToken).ConfigureAwait(false);
            if (error is not null)
            {
                errors.Add(error);
            }
            else
            {
                workingDirectory = value;
            }
        }

        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var redactedEnvironment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, template) in settings.EnvTemplates)
        {
            var (value, redacted, error) = await RenderValueAsync(context, renderer, template, cancellationToken).ConfigureAwait(false);
            if (error is not null)
            {
                errors.Add(error);
                continue;
            }

            environment[key] = value!;
            redactedEnvironment[key] = redacted!;
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new RenderedCommand(args, workingDirectory, environment, redactedArgs, redactedEnvironment), errors);
    }

    /// <summary>
    /// Renders one setting value. A value that is, in its entirety, a secret reference
    /// ("keystore:..." / "env:...") is resolved through <see cref="TargetContext.Secrets"/> and
    /// used verbatim - this is the only way to hand a token to a vendor CLI without the token
    /// ever sitting in the manifest. Anything else goes through <see cref="TemplateRenderer"/>.
    /// </summary>
    private static async Task<(string? Value, string? Redacted, string? Error)> RenderValueAsync(
        TargetContext context, TemplateRenderer renderer, string raw, CancellationToken cancellationToken)
    {
        if (SecretRef.TryParse(raw, out var secretRef, out _))
        {
            var resolved = await context.Secrets.ResolveAsync(secretRef!, cancellationToken).ConfigureAwait(false);
            if (resolved is null)
            {
                return (
                    null,
                    null,
                    $"Target '{context.Definition.Name}': secret '{secretRef}' is not set. Configure it in the " +
                    "OS keystore or the referenced environment variable.");
            }

            return (resolved, Diagnostics.SecretRedactor.Placeholder, null);
        }

        try
        {
            var value = renderer.Render(raw);
            return (value, value, null);
        }
        catch (FormatException ex)
        {
            return (null, null, $"Target '{context.Definition.Name}': {ex.Message}");
        }
    }

    private static TemplateRenderer BuildRenderer(TargetContext context)
    {
        var extra = new Dictionary<string, string>(StringComparer.Ordinal);
        if (context.Artifact is not null)
        {
            extra["artifact"] = context.Artifact.Path;
        }

        return TemplateRenderer.ForTarget(context.Manifest.Version, context.Manifest.Game, context.Definition.Name, extra);
    }

    private static string FormatCommandLine(string command, IReadOnlyList<string> args)
        => args.Count == 0 ? command : $"{command} {string.Join(' ', args.Select(QuoteIfNeeded))}";

    private static string QuoteIfNeeded(string arg)
        => arg.Length == 0 || arg.Contains(' ') ? $"\"{arg}\"" : arg;

    /// <summary>
    /// Finds <paramref name="command"/> as BuildPort's own shell would: as a path (checked
    /// directly) when it contains a directory separator, otherwise searched across PATH with the
    /// platform's executable extensions. Only used to give a clear preflight error early -
    /// launching the process still lets the OS do its own resolution.
    /// </summary>
    private static string? ResolveExecutable(string command)
    {
        if (command.Contains(Path.DirectorySeparatorChar) || command.Contains(Path.AltDirectorySeparatorChar))
        {
            var full = Path.GetFullPath(command);
            return File.Exists(full) ? full : null;
        }

        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

        // The empty extension has to come first. PATHEXT never contains it, so a command already
        // written with its extension - "butler.exe", the normal way to write it on Windows - would
        // otherwise only ever be probed as "butler.exe.COM", "butler.exe.EXE" and never found.
        string[] extensions = OperatingSystem.IsWindows()
            ?
            [
                string.Empty,
                .. (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT")
                    .Split(';', StringSplitOptions.RemoveEmptyEntries),
            ]
            : [string.Empty];

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, command + extension);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private sealed record RenderedCommand(
        IReadOnlyList<string> Args,
        string? WorkingDirectory,
        IReadOnlyDictionary<string, string> Environment,
        IReadOnlyList<string> RedactedArgs,
        IReadOnlyDictionary<string, string> RedactedEnvironment);

    /// <summary>Typed, validated view of an "exec" target's settings.</summary>
    private sealed record ExecSettings
    {
        public required string Command { get; init; }

        public required IReadOnlyList<string> ArgTemplates { get; init; }

        public string? WorkingDirTemplate { get; init; }

        public Regex? SuccessOutputRegex { get; init; }

        public required IReadOnlyDictionary<string, string> EnvTemplates { get; init; }

        public static ExecSettings Parse(TargetDefinition definition)
        {
            var settings = new TargetSettings(definition);

            return new ExecSettings
            {
                Command = settings.GetRequiredString("command"),
                ArgTemplates = settings.GetStringList("args"),
                WorkingDirTemplate = settings.GetStringOrDefault("working_dir"),
                SuccessOutputRegex = ParseSuccessOutput(settings.GetStringOrDefault("success_output"), definition.Name),
                EnvTemplates = ParseEnvSection(definition),
            };
        }

        private static Regex? ParseSuccessOutput(string? pattern, string targetName)
        {
            if (pattern is null)
            {
                return null;
            }

            try
            {
                return new Regex(pattern, RegexOptions.Multiline);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException(
                    $"Target '{targetName}', setting 'success_output': '{pattern}' is not a valid regular " +
                    $"expression: {ex.Message}");
            }
        }

        /// <summary>
        /// 'env' has caller-chosen keys (variable names), so it cannot go through
        /// <see cref="TargetSettings"/>'s fixed-key API - it is read directly off the raw
        /// manifest mapping instead, the same YamlDotNet scalar-to-string conversion applied.
        /// </summary>
        private static IReadOnlyDictionary<string, string> ParseEnvSection(TargetDefinition definition)
        {
            if (!definition.Settings.TryGetValue("env", out var raw) || raw is null)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            if (raw is not Dictionary<string, object?> nested)
            {
                throw new InvalidOperationException(
                    $"Target '{definition.Name}', setting 'env': expected a nested mapping of NAME: value pairs, " +
                    $"got '{raw}'.");
            }

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in nested)
            {
                result[key] = value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            return result;
        }
    }
}
