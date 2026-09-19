namespace BuildPort.Core.Validation;

/// <summary>
/// Built-in Unity build sanity checks, ported from the battle-tested
/// <c>Get-PreflightReport</c> in RTGamesUploader.ps1: exactly one game executable in the build
/// root, its matching <c>_Data</c> folder, and no leftover editor/runtime junk anywhere inside.
///
/// Cross-platform note: name and extension comparisons are always case-insensitive, because
/// validation can run on a Linux CI runner against a Windows Unity build (a ".exe" file stays
/// a ".exe" file regardless of the runner's OS - this is about file names, not about
/// <see cref="OperatingSystem.IsWindows"/>).
///
/// Honest limitation: a Linux/macOS Unity build's executable has no extension, and there is no
/// reliable way to pick "the" game executable out of an arbitrary extensionless file among many
/// without guessing - guessing wrong would be worse than not checking. The "exactly one exe" and
/// "matching _Data folder" checks below therefore only fire when the build root contains at
/// least one ".exe" file at all (which includes UnityCrashHandler64.exe, so a Windows build
/// missing its real game exe still trips this). When no ".exe" exists anywhere in the root, this
/// specific pair of checks is skipped and the report says so, rather than validating a folder
/// layout for a platform this code cannot actually recognize.
/// </summary>
public static class UnityBuildRules
{
    private const string CrashHandlerFileName = "UnityCrashHandler64.exe";
    private const string PlayerLogsDirectoryName = "PlayerLogs";
    private const string BurstDebugDirectorySuffix = "_BurstDebugInformation_DoNotShip";
    private const int MaxListedPaths = 10;

    private static readonly string[] ForbiddenExtensions = [".log", ".save", ".profile", ".cache", ".tmp"];

    public static ValidationReport Validate(ArtifactFileTree tree)
    {
        if (tree.IsSingleFile)
        {
            // Defensive: BuildValidator already skips this call for single-file artifacts, but
            // this type is public and callable directly, so it must not misbehave if it is.
            return new ValidationReport
            {
                Details = ["Skipped Unity build-layout checks: artifact is a single file, not a folder."],
            };
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var details = new List<string>();

        ValidateGameExecutable(tree, errors, details);
        ValidateForbiddenFiles(tree, errors, details);
        ValidateForbiddenDirectories(tree, errors, details);

        details.Add($"Files: {tree.Files.Count}");
        details.Add($"Size: {FormatSize(tree.TotalSizeBytes)}");

        return new ValidationReport { Errors = errors, Warnings = warnings, Details = details };
    }

    private static void ValidateGameExecutable(ArtifactFileTree tree, List<string> errors, List<string> details)
    {
        var rootExeFiles = tree.Files
            .Where(f => IsRootLevel(f.RelativePath) && HasExtension(f.RelativePath, ".exe"))
            .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (rootExeFiles.Count == 0)
        {
            details.Add(
                "Skipped Windows executable/_Data check: no .exe file found in the build root " +
                "(likely a non-Windows Unity build; BuildPort cannot reliably identify a Linux/macOS " +
                "player executable by name alone).");
            return;
        }

        var gameExecutables = rootExeFiles
            .Where(f => !string.Equals(f.RelativePath, CrashHandlerFileName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (gameExecutables.Count != 1)
        {
            var found = gameExecutables.Count == 0 ? "none" : string.Join(", ", gameExecutables.Select(f => f.RelativePath));
            errors.Add(
                $"Expected exactly one game .exe in the build root (excluding {CrashHandlerFileName}); " +
                $"found {gameExecutables.Count}: {found}.");
            return;
        }

        var exe = gameExecutables[0];
        details.Add($"Game executable: {exe.RelativePath}");

        var dataDirectoryName = Path.GetFileNameWithoutExtension(exe.RelativePath) + "_Data";
        var hasDataDirectory = tree.Directories.Any(
            d => IsRootLevel(d) && string.Equals(d, dataDirectoryName, StringComparison.OrdinalIgnoreCase));

        if (!hasDataDirectory)
        {
            errors.Add($"Missing Unity data folder '{dataDirectoryName}' next to game executable '{exe.RelativePath}'.");
        }
    }

    private static void ValidateForbiddenFiles(ArtifactFileTree tree, List<string> errors, List<string> details)
    {
        var forbidden = tree.Files
            .Where(f =>
                string.Equals(GetName(f.RelativePath), "steam_appid.txt", StringComparison.OrdinalIgnoreCase) ||
                ForbiddenExtensions.Any(ext => HasExtension(f.RelativePath, ext)))
            .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(f => f.RelativePath)
            .ToList();

        if (forbidden.Count == 0)
        {
            return;
        }

        errors.Add($"Found {forbidden.Count} forbidden runtime file(s) that must not ship (steam_appid.txt, .log, .save, .profile, .cache, .tmp).");
        AppendTruncated(details, "Forbidden file", forbidden);
    }

    private static void ValidateForbiddenDirectories(ArtifactFileTree tree, List<string> errors, List<string> details)
    {
        var forbidden = tree.Directories
            .Where(d =>
                GetName(d).EndsWith(BurstDebugDirectorySuffix, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(GetName(d), PlayerLogsDirectoryName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (forbidden.Count == 0)
        {
            return;
        }

        errors.Add($"Found {forbidden.Count} forbidden directory(ies) that must not ship (*{BurstDebugDirectorySuffix}, {PlayerLogsDirectoryName}).");
        AppendTruncated(details, "Forbidden directory", forbidden);
    }

    /// <summary>Adds up to <see cref="MaxListedPaths"/> entries plus an "...and N more" summary, so a build with thousands of offending files does not drown the report.</summary>
    private static void AppendTruncated(List<string> details, string label, IReadOnlyList<string> paths)
    {
        foreach (var path in paths.Take(MaxListedPaths))
        {
            details.Add($"{label}: {path}");
        }

        var remaining = paths.Count - MaxListedPaths;
        if (remaining > 0)
        {
            details.Add($"...and {remaining} more");
        }
    }

    private static bool IsRootLevel(string relativePath) => !relativePath.Contains('/');

    private static bool HasExtension(string relativePath, string extension)
        => string.Equals(Path.GetExtension(relativePath), extension, StringComparison.OrdinalIgnoreCase);

    private static string GetName(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash < 0 ? relativePath : relativePath[(slash + 1)..];
    }

    private static string FormatSize(long bytes)
    {
        const double Kb = 1024;
        const double Mb = Kb * 1024;
        const double Gb = Mb * 1024;

        return bytes switch
        {
            _ when bytes >= Gb => $"{bytes / Gb:N2} GB",
            _ when bytes >= Mb => $"{bytes / Mb:N2} MB",
            _ when bytes >= Kb => $"{bytes / Kb:N2} KB",
            _ => $"{bytes} B",
        };
    }
}
