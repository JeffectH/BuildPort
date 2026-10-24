using System.Text;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Targets;

public sealed class VkTarget : ITarget
{
    public string Type => "vk";

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        VkSettings settings;
        try
        {
            settings = VkSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(name, ex.Message);
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var details = new List<string>();

        var token = await context.Secrets.ResolveAsync(settings.TokenRef, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(token))
        {
            errors.Add(MissingSecretMessage(name, settings.TokenRef));
        }

        if (context.Artifact is null)
        {
            errors.Add(MissingArtifactMessage(name));
        }
        else if (context.Artifact.Kind != ArtifactKind.Directory)
        {
            errors.Add(NotDirectoryArtifactMessage(name, context.Artifact.Name, context.Artifact.Kind));
        }
        else if (!Directory.Exists(context.Artifact.Path))
        {
            errors.Add($"Artifact directory '{context.Artifact.Path}' does not exist.");
        }
        else if (!Directory.EnumerateFileSystemEntries(context.Artifact.Path).Any())
        {
            errors.Add($"Artifact directory '{context.Artifact.Path}' is empty. VK Play needs an actual build in it.");
        }

        var assemblyDir = context.ResolvePath(settings.AssemblyDirRaw);
        if (!Directory.Exists(assemblyDir))
        {
            errors.Add(
                $"Target '{name}': assembly_dir '{assemblyDir}' does not exist. Point it at the VK Play " +
                "GameCenter assembly folder (the one that holds build.ini), not the build output.");
        }
        else
        {
            var buildIniPath = Path.Combine(assemblyDir, "build.ini");
            if (!File.Exists(buildIniPath))
            {
                errors.Add(
                    $"Target '{name}': '{assemblyDir}' has no build.ini. Point assembly_dir at the VK Play " +
                    "GameCenter assembly folder, not the build output.");
            }
            else
            {
                var ini = ParseIniValues(ReadTextAutoDetect(buildIniPath));

                if (!ini.TryGetValue("GameId", out var gameId) || string.IsNullOrWhiteSpace(gameId))
                {
                    errors.Add(
                        $"Target '{name}': '{buildIniPath}' has no 'GameId'. This does not look like a valid " +
                        "VK Play build.ini.");
                }
                else
                {
                    details.Add($"GameId: {gameId}");
                }

                if (ini.TryGetValue("GameTitle", out var gameTitle) && !string.IsNullOrWhiteSpace(gameTitle))
                {
                    details.Add($"GameTitle: {gameTitle}");
                }

                if (ini.TryGetValue("DistribName", out var distribName) && !string.IsNullOrWhiteSpace(distribName))
                {
                    details.Add($"DistribName: {distribName}");
                }

                if (ini.TryGetValue("Token", out var iniToken) && !string.IsNullOrWhiteSpace(iniToken))
                {
                    warnings.Add(
                        $"'{buildIniPath}' has a 'Token=' value saved in plaintext. BuildPort uploads with its " +
                        "own token from the secret store for this run - remove the line from build.ini so the " +
                        "vendor GUI, and anyone who opens this file, stop seeing a live token.");
                }
            }
        }

        if (context.Artifact is not null
            && context.Artifact.Kind == ArtifactKind.Directory
            && Directory.Exists(assemblyDir)
            && PathsOverlap(context.Artifact.Path, assemblyDir))
        {
            errors.Add(
                $"Target '{name}': artifact directory '{context.Artifact.Path}' and assembly_dir " +
                $"'{assemblyDir}' overlap. bstool.exe would end up packing its own assembly folder into the " +
                "upload (or vice versa). Point them at two separate folders.");
        }

        var (bsToolPath, bsToolError) = await ResolveBsToolAsync(context, settings, name, cancellationToken).ConfigureAwait(false);
        if (bsToolError is not null)
        {
            errors.Add(bsToolError);
        }
        else
        {
            details.Add($"bstool: {bsToolPath}");
        }

        return new PreflightResult
        {
            TargetName = name,
            Errors = errors,
            Warnings = warnings,
            Details = details,
        };
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        VkSettings settings;
        try
        {
            settings = VkSettings.Parse(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        if (context.Artifact is null)
        {
            return TargetResult.Failure(name, MissingArtifactMessage(name));
        }

        if (context.Artifact.Kind != ArtifactKind.Directory)
        {
            return TargetResult.Failure(name, NotDirectoryArtifactMessage(name, context.Artifact.Name, context.Artifact.Kind));
        }

        var assemblyDir = context.ResolvePath(settings.AssemblyDirRaw);
        if (!Directory.Exists(assemblyDir))
        {
            return TargetResult.Failure(
                name,
                $"Target '{name}': assembly_dir '{assemblyDir}' does not exist.");
        }

        var buildIniPath = Path.Combine(assemblyDir, "build.ini");
        string? gameTitle = null;
        string? gameId = null;
        if (File.Exists(buildIniPath))
        {
            var ini = ParseIniValues(ReadTextAutoDetect(buildIniPath));
            ini.TryGetValue("GameTitle", out gameTitle);
            ini.TryGetValue("GameId", out gameId);
        }

        var buildDirArg = EnsureTrailingSeparator(context.Artifact.Path);
        var assemblyDirArg = EnsureTrailingSeparator(assemblyDir);

        if (context.DryRun)
        {
            var displayBsTool = settings.BsToolPathOverride is null ? "bstool.exe" : Path.GetFullPath(settings.BsToolPathOverride);
            var redactedCommand = BuildCommandLine(displayBsTool, assemblyDirArg, buildDirArg, SecretRedactor.Placeholder);
            var gameSuffix = gameId is null ? string.Empty : $" (GameId={gameId}{(gameTitle is null ? string.Empty : $", GameTitle={gameTitle}")})";
            context.Logger.Info(
                $"[dry run] vk '{name}': would run `{redactedCommand}` with working directory '{assemblyDirArg}'{gameSuffix}.");
            return TargetResult.Success(name, "Dry run: would run bstool.exe.");
        }

        var token = await context.Secrets.ResolveAsync(settings.TokenRef, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(token))
        {
            return TargetResult.Failure(name, MissingSecretMessage(name, settings.TokenRef));
        }

        var (bsToolPath, bsToolError) = await ResolveBsToolAsync(context, settings, name, cancellationToken).ConfigureAwait(false);
        if (bsToolError is not null)
        {
            return TargetResult.Failure(name, bsToolError);
        }

        var args = new List<string>
        {
            assemblyDirArg,
            $"-src={buildDirArg}",
            $"-token={token}",
            "-skipselfupdate",
            "-skipuseractionurl",
        };

        var redactedCommandLine = BuildCommandLine(bsToolPath!, assemblyDirArg, buildDirArg, SecretRedactor.Placeholder);
        context.Logger.Info($"vk '{name}': running `{redactedCommandLine}` with working directory '{assemblyDirArg}'. This can take 15-50 minutes for a full build.");

        var spec = new ProcessSpec
        {
            FileName = bsToolPath!,
            Arguments = args,
            WorkingDirectory = assemblyDir,
        };

        ProcessResult result;
        try
        {
            result = await context.Processes.RunAsync(spec, onLine: null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return TargetResult.Failure(name, $"Could not start bstool.exe: {ex.Message}");
        }

        context.Logger.Warning(
            $"vk '{name}': the VK Play GameCenter Uploader writes the full bstool.exe command line - including " +
            "the -token argument - into its own log next to bstool.exe (observed as main.log). BuildPort cannot " +
            "suppress that vendor log; restrict access to it and rotate the token if it was ever shared or backed up.");

        if (!result.Succeeded)
        {
            return TargetResult.Failure(name, $"bstool.exe exited with code {result.ExitCode}.");
        }

        var gameLabel = gameTitle ?? gameId ?? "this build";
        return TargetResult.Success(name, $"bstool.exe assembled '{gameLabel}' from '{assemblyDir}'.");
    }

    private static string BuildCommandLine(string bsToolPath, string assemblyDirArg, string buildDirArg, string token)
        => $"{bsToolPath} {assemblyDirArg} -src={buildDirArg} -token={token} -skipselfupdate -skipuseractionurl";

    private static async Task<(string? Path, string? Error)> ResolveBsToolAsync(
        TargetContext context, VkSettings settings, string targetName, CancellationToken cancellationToken)
    {
        if (settings.BsToolPathOverride is not null)
        {
            var full = Path.GetFullPath(settings.BsToolPathOverride);
            return File.Exists(full)
                ? (full, null)
                : (null, $"Target '{targetName}': 'bstool_path' points to '{full}', which does not exist. Fix " +
                         "the path, or remove the override so BuildPort resolves bstool from its tool registry.");
        }

        var installed = await context.Tools.IsInstalledAsync(ToolRegistry.BsTool, cancellationToken).ConfigureAwait(false);
        if (!installed)
        {
            return (null, $"Target '{targetName}': bstool.exe was not found. {ToolRegistry.BsToolDefinition.ManualInstallHint}");
        }

        var path = await context.Tools.GetToolPathAsync(ToolRegistry.BsTool, cancellationToken).ConfigureAwait(false);
        return (path, null);
    }

    private static string EnsureTrailingSeparator(string path)
    {
        var full = Path.GetFullPath(path);
        return full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
    }

    private static bool PathsOverlap(string a, string b)
    {
        var normalizedA = NormalizeDirectory(a);
        var normalizedB = NormalizeDirectory(b);
        return normalizedA.Equals(normalizedB, StringComparison.OrdinalIgnoreCase)
            || normalizedA.StartsWith(normalizedB, StringComparison.OrdinalIgnoreCase)
            || normalizedB.StartsWith(normalizedA, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeDirectory(string path)
    {
        var full = Path.GetFullPath(path);
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    /// <summary>
    /// Reads build.ini as text, detecting its encoding from a byte-order mark. The VK Play GameCenter
    /// Uploader writes it as UTF-16 with a BOM; a hand-edited or regenerated copy may be plain UTF-8.
    /// </summary>
    private static string ReadTextAutoDetect(string path)
    {
        var bytes = File.ReadAllBytes(path);

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static Dictionary<string, string> ParseIniValues(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] is ';' or '#' or '[')
            {
                continue;
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            result[key] = value;
        }

        return result;
    }

    private static string MissingArtifactMessage(string targetName)
        => $"Target '{targetName}' needs an artifact, but none is configured. Add 'artifact: <name>' to this target.";

    private static string NotDirectoryArtifactMessage(string targetName, string artifactName, ArtifactKind kind)
        => $"Target '{targetName}' publishes a build FOLDER to VK Play, but artifact '{artifactName}' resolved " +
           $"to kind '{kind}'. Point it at a 'directory' artifact instead.";

    private static string MissingSecretMessage(string targetName, SecretRef secretRef)
        => $"Target '{targetName}': secret '{secretRef}' for 'token' is not set. Configure it in the OS " +
           "keystore or the referenced environment variable.";

    /// <summary>Typed, validated view of a "vk" target's settings.</summary>
    private sealed record VkSettings
    {
        public required SecretRef TokenRef { get; init; }

        public required string AssemblyDirRaw { get; init; }

        public string? BsToolPathOverride { get; init; }

        public static VkSettings Parse(TargetDefinition definition)
        {
            var settings = new TargetSettings(definition);

            return new VkSettings
            {
                TokenRef = settings.GetRequiredSecretRef("token"),
                AssemblyDirRaw = settings.GetRequiredString("assembly_dir"),
                BsToolPathOverride = settings.GetStringOrDefault("bstool_path"),
            };
        }
    }
}
