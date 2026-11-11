using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;

namespace BuildPort.Core.Validation;

/// <summary>One file discovered while walking an artifact.</summary>
public sealed record FileEntry
{
    public required string AbsolutePath { get; init; }

    /// <summary>Path relative to the artifact root, using forward slashes, case preserved as on disk.</summary>
    public required string RelativePath { get; init; }

    public required long SizeBytes { get; init; }
}

/// <summary>
/// One walk of an artifact's file tree, shared by every validation rule. An artifact can hold
/// tens of thousands of files, so it is walked exactly once here and reused, never re-enumerated
/// per rule.
/// </summary>
public sealed record ArtifactFileTree
{
    /// <summary>Absolute path to the artifact root (the folder, or the single file itself).</summary>
    public required string RootPath { get; init; }

    /// <summary>True when the artifact is a single file rather than a folder.</summary>
    public required bool IsSingleFile { get; init; }

    public required IReadOnlyList<FileEntry> Files { get; init; }

    /// <summary>Every directory found under the root, as paths relative to it (forward slashes).</summary>
    public required IReadOnlyList<string> Directories { get; init; }

    public long TotalSizeBytes => Files.Sum(f => f.SizeBytes);

    public static ArtifactFileTree Walk(string rootPath, bool isSingleFile)
    {
        var fullRoot = Path.GetFullPath(rootPath);

        if (isSingleFile)
        {
            var info = new FileInfo(fullRoot);
            if (!info.Exists)
            {
                throw new FileNotFoundException($"Artifact file does not exist: {fullRoot}", fullRoot);
            }

            return new ArtifactFileTree
            {
                RootPath = fullRoot,
                IsSingleFile = true,
                Files = [new FileEntry { AbsolutePath = fullRoot, RelativePath = info.Name, SizeBytes = info.Length }],
                Directories = [],
            };
        }

        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"Artifact directory does not exist: {fullRoot}");
        }

        var directories = Directory.EnumerateDirectories(fullRoot, "*", SearchOption.AllDirectories)
            .Select(dir => ToRelative(fullRoot, dir))
            .ToList();

        var files = Directory.EnumerateFiles(fullRoot, "*", SearchOption.AllDirectories)
            .Select(path =>
            {
                var info = new FileInfo(path);
                return new FileEntry { AbsolutePath = path, RelativePath = ToRelative(fullRoot, path), SizeBytes = info.Length };
            })
            .ToList();

        return new ArtifactFileTree { RootPath = fullRoot, IsSingleFile = false, Files = files, Directories = directories };
    }

    private static string ToRelative(string root, string fullPath) => Path.GetRelativePath(root, fullPath).Replace('\\', '/');
}

/// <summary>
/// Orchestrates build validation: walks the artifact once, then runs the built-in Unity checks
/// (<see cref="UnityBuildRules"/>) and the manifest's declarative rules (<see cref="DeclarativeRules"/>)
/// against that single walk, collecting every problem into one report instead of stopping at the
/// first failure - a build can have several unrelated issues, and reporting only one means a
/// second CI run just to find the next.
/// </summary>
public sealed class BuildValidator
{
    private readonly IBuildPortLogger _logger;

    public BuildValidator(IBuildPortLogger logger) => _logger = logger;

    public ValidationReport Validate(ValidationDefinition definition, ResolvedArtifact artifact)
    {
        _logger.Debug($"Validating artifact '{artifact.Name}' at '{artifact.Path}'.");

        if (definition.UnityDefaults && artifact.Kind == ArtifactKind.Directory)
        {
            RemoveSteamAppIdFiles(artifact.Path);
        }

        // A Zip artifact is a single file on disk just as much as a File artifact is. Treating only
        // File as single-file made every zip - the artifact every cloud and server target uses -
        // get walked as if it were a directory, which throws.
        var tree = ArtifactFileTree.Walk(artifact.Path, artifact.Kind != ArtifactKind.Directory);

        var reports = new List<ValidationReport>();

        if (definition.UnityDefaults)
        {
            reports.Add(tree.IsSingleFile
                ? new ValidationReport
                {
                    // A single-file artifact (e.g. a zip) has no folder layout to check - Unity's
                    // exe/_Data/forbidden-directory rules are meaningless against one file.
                    Details = [$"Skipped Unity build-layout checks for artifact '{artifact.Name}': it is a single file, not a folder."],
                }
                : UnityBuildRules.Validate(tree));
        }

        reports.Add(DeclarativeRules.Validate(definition.Rules, artifact.Name, tree));

        var report = ValidationReport.Merge(reports);
        _logger.Info(report.Succeeded
            ? $"Validation passed for artifact '{artifact.Name}'."
            : $"Validation failed for artifact '{artifact.Name}': {report.Errors.Count} error(s).");

        return report;
    }

    // Unity writes steam_appid.txt next to the exe for running outside the Steam client; shipping it
    // lets the game start without Steam. It is a known byproduct of every Unity build, so it is
    // removed here rather than failing the run. If the delete fails the file stays in the tree and
    // UnityBuildRules still reports it as forbidden, so a locked file cannot slip through.
    private void RemoveSteamAppIdFiles(string root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive };

        foreach (var file in Directory.EnumerateFiles(root, "steam_appid.txt", options).ToList())
        {
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                _logger.Warning($"Removed '{Path.GetRelativePath(root, file)}' from the build: it must not ship.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warning($"Could not remove '{file}': {ex.Message}");
            }
        }
    }
}
