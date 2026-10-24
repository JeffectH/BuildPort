using System.Collections.Concurrent;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;

namespace BuildPort.Core.Artifacts;

/// <summary>
/// Narrow seam over the manifest's file-name templating (substituting things like
/// <c>{version}</c> and <c>{game}</c>, and sanitizing the result into a legal file name).
/// The real implementation is <c>BuildPort.Core.Manifest.TemplateRenderer</c>, written
/// separately; <see cref="ArtifactResolver"/> only needs this one method, so it depends on
/// this interface instead of that concrete type to avoid blocking on it. Wiring a
/// <c>TemplateRenderer</c>-backed adapter into callers of <see cref="ArtifactResolver"/> is a
/// follow-up once both land.
/// </summary>
public interface IFileNameTemplate
{
    /// <summary>Renders a template such as "{game}_{version}.zip" into a final file name.</summary>
    string Render(string template);
}

/// <summary>
/// Turns <see cref="ReleaseManifest.Artifacts"/> entries into <see cref="ResolvedArtifact"/> on
/// demand. Directory and File artifacts are just validated and measured; Zip artifacts are
/// packaged into the working directory the first time they're asked for and reused after that,
/// because packaging a multi-gigabyte build more than once is not acceptable.
/// </summary>
public sealed class ArtifactResolver
{
    /// <summary>
    /// Guards against a manifest authoring mistake where 'from' references cycle back on
    /// themselves (a Zip artifact only 2-3 levels of 'from' deep is a reasonable manifest;
    /// anything past this depth is a cycle, not a legitimate chain) - StackOverflowException
    /// can't be caught, so this must be checked before recursing, not after.
    /// </summary>
    private const int MaxFromChainDepth = 16;

    private readonly ReleaseManifest _manifest;
    private readonly string _baseDirectory;
    private readonly string _workingDirectory;
    private readonly ZipPackager _zipPackager;
    private readonly IBuildPortLogger _logger;
    private readonly IFileNameTemplate _fileNameTemplate;

    /// <summary>
    /// One entry per artifact name, holding the in-flight or completed resolution. A
    /// <see cref="Lazy{T}"/> rather than the task itself: <see cref="ConcurrentDictionary{TKey,TValue}.GetOrAdd(TKey,Func{TKey,TValue})"/>
    /// may invoke its value factory more than once under contention, but only the winning
    /// value is stored - if that factory were "start zipping", the losing calls would have
    /// already started (and wasted) a second compression before losing. Constructing a
    /// <see cref="Lazy{T}"/> is cheap and side-effect-free, so racing to construct it is fine;
    /// only its <c>.Value</c> access - guarded by <see cref="LazyThreadSafetyMode.ExecutionAndPublication"/> -
    /// actually starts the work, and exactly one caller does that.
    /// </summary>
    private readonly ConcurrentDictionary<string, Lazy<Task<ResolvedArtifact>>> _cache = new(StringComparer.Ordinal);

    public ArtifactResolver(
        ReleaseManifest manifest,
        string baseDirectory,
        string workingDirectory,
        ZipPackager zipPackager,
        IBuildPortLogger logger,
        IFileNameTemplate fileNameTemplate)
    {
        _manifest = manifest;
        _baseDirectory = Path.GetFullPath(baseDirectory);
        _workingDirectory = Path.GetFullPath(workingDirectory);
        _zipPackager = zipPackager;
        _logger = logger;
        _fileNameTemplate = fileNameTemplate;
    }

    /// <summary>Resolves one artifact by name, packaging it if it is a Zip and not yet cached.</summary>
    public Task<ResolvedArtifact> ResolveAsync(string artifactName, CancellationToken cancellationToken)
        => ResolveAsync(artifactName, fromDepth: 0, cancellationToken);

    /// <summary>
    /// True when the artifact's underlying path already exists on disk, without doing any work
    /// to create it. For Directory/File this is just an existence check; for Zip it checks
    /// whether the output zip is already sitting in the working directory from an earlier
    /// resolve (in this process or a previous run) - it never compresses. Used by
    /// preflight and by --dry-run, where BuildPort must not zip a multi-gigabyte build just to
    /// answer "would this succeed?".
    /// </summary>
    public bool IsMaterialized(string artifactName)
    {
        var definition = GetDefinitionOrThrow(artifactName);

        return definition.Kind switch
        {
            ArtifactKind.Directory => Directory.Exists(ResolveSourcePath(definition, artifactName)),
            ArtifactKind.File => File.Exists(ResolveSourcePath(definition, artifactName)),
            ArtifactKind.Zip => File.Exists(ResolveZipDestinationPath(artifactName, definition)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(artifactName), definition.Kind, $"Unknown artifact kind for artifact '{artifactName}'."),
        };
    }

    private Task<ResolvedArtifact> ResolveAsync(string artifactName, int fromDepth, CancellationToken cancellationToken)
    {
        var definition = GetDefinitionOrThrow(artifactName);

        var lazy = _cache.GetOrAdd(
            artifactName,
            _ => new Lazy<Task<ResolvedArtifact>>(
                () => ResolveCoreAsync(artifactName, definition, fromDepth, cancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication));

        return AwaitAndUncacheOnFailureAsync(artifactName, lazy);
    }

    /// <summary>
    /// A failed resolve (the source folder was missing, the operation was cancelled, ...) must
    /// not poison the cache forever - remove the failed entry so a later call for the same
    /// artifact gets a fresh attempt instead of the same cached exception every time.
    /// </summary>
    private async Task<ResolvedArtifact> AwaitAndUncacheOnFailureAsync(string artifactName, Lazy<Task<ResolvedArtifact>> lazy)
    {
        try
        {
            return await lazy.Value.ConfigureAwait(false);
        }
        catch
        {
            _cache.TryRemove(new KeyValuePair<string, Lazy<Task<ResolvedArtifact>>>(artifactName, lazy));
            throw;
        }
    }

    private Task<ResolvedArtifact> ResolveCoreAsync(
        string artifactName, ArtifactDefinition definition, int fromDepth, CancellationToken cancellationToken)
        => definition.Kind switch
        {
            ArtifactKind.Directory => Task.FromResult(ResolveDirectory(artifactName, definition)),
            ArtifactKind.File => Task.FromResult(ResolveFile(artifactName, definition)),
            ArtifactKind.Zip => ResolveZipAsync(artifactName, definition, fromDepth, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(
                nameof(definition), definition.Kind, $"Unknown artifact kind for artifact '{artifactName}'."),
        };

    private ResolvedArtifact ResolveDirectory(string artifactName, ArtifactDefinition definition)
    {
        var path = ResolveSourcePath(definition, artifactName);
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException(
                $"Artifact '{artifactName}' points to directory '{path}', which does not exist. " +
                "Check the 'path' entry for this artifact in the manifest, and that the build actually " +
                "produced this folder before BuildPort ran.");
        }

        var sizeBytes = new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        var resolved = new ResolvedArtifact { Name = artifactName, Kind = ArtifactKind.Directory, Path = path, SizeBytes = sizeBytes };
        _logger.Debug($"Resolved artifact '{artifactName}' to directory '{path}' ({sizeBytes} bytes).");
        return resolved;
    }

    private ResolvedArtifact ResolveFile(string artifactName, ArtifactDefinition definition)
    {
        var path = ResolveSourcePath(definition, artifactName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Artifact '{artifactName}' points to file '{path}', which does not exist. " +
                "Check the 'path' entry for this artifact in the manifest, and that the build actually " +
                "produced this file before BuildPort ran.",
                path);
        }

        var sizeBytes = new FileInfo(path).Length;
        var resolved = new ResolvedArtifact { Name = artifactName, Kind = ArtifactKind.File, Path = path, SizeBytes = sizeBytes };
        _logger.Debug($"Resolved artifact '{artifactName}' to file '{path}' ({sizeBytes} bytes).");
        return resolved;
    }

    private async Task<ResolvedArtifact> ResolveZipAsync(
        string artifactName, ArtifactDefinition definition, int fromDepth, CancellationToken cancellationToken)
    {
        if (fromDepth >= MaxFromChainDepth)
        {
            throw new InvalidOperationException(
                $"Artifact '{artifactName}' has more than {MaxFromChainDepth} chained 'from' references. " +
                "Check the manifest for a cycle (two artifacts pointing at each other via 'from').");
        }

        if (string.IsNullOrEmpty(definition.From))
        {
            throw new InvalidOperationException(
                $"Artifact '{artifactName}' has kind 'Zip' but no 'from' source configured. " +
                "Add a 'from: <artifact name>' entry pointing at the folder to zip.");
        }

        var source = await ResolveAsync(definition.From, fromDepth + 1, cancellationToken).ConfigureAwait(false);
        if (source.Kind != ArtifactKind.Directory)
        {
            throw new InvalidOperationException(
                $"Artifact '{artifactName}' zips artifact '{definition.From}', but that artifact resolved " +
                $"to kind '{source.Kind}', not 'Directory'. A Zip artifact's 'from' must point at a folder.");
        }

        var destinationPath = ResolveZipDestinationPath(artifactName, definition);

        _logger.Info($"Packaging artifact '{artifactName}' from '{source.Path}' into '{destinationPath}'.");
        await _zipPackager.CreateAsync(source.Path, destinationPath, cancellationToken: cancellationToken).ConfigureAwait(false);

        var sizeBytes = new FileInfo(destinationPath).Length;
        _logger.Info($"Packaged artifact '{artifactName}' into '{destinationPath}' ({sizeBytes} bytes).");
        return new ResolvedArtifact { Name = artifactName, Kind = ArtifactKind.Zip, Path = destinationPath, SizeBytes = sizeBytes };
    }

    private string ResolveZipDestinationPath(string artifactName, ArtifactDefinition definition)
    {
        if (string.IsNullOrEmpty(definition.FileNameTemplate))
        {
            throw new InvalidOperationException(
                $"Artifact '{artifactName}' has kind 'Zip' but no 'fileNameTemplate' configured. " +
                "Add a 'fileNameTemplate' entry, e.g. \"{game}_{version}.zip\".");
        }

        var fileName = _fileNameTemplate.Render(definition.FileNameTemplate);
        return Path.Combine(_workingDirectory, fileName);
    }

    private string ResolveSourcePath(ArtifactDefinition definition, string artifactName)
    {
        if (string.IsNullOrEmpty(definition.Path))
        {
            throw new InvalidOperationException(
                $"Artifact '{artifactName}' has kind '{definition.Kind}' but no 'path' configured.");
        }

        return Path.IsPathRooted(definition.Path)
            ? Path.GetFullPath(definition.Path)
            : Path.GetFullPath(Path.Combine(_baseDirectory, definition.Path));
    }

    private ArtifactDefinition GetDefinitionOrThrow(string artifactName)
    {
        if (_manifest.Artifacts.TryGetValue(artifactName, out var definition))
        {
            return definition;
        }

        var available = string.Join(", ", _manifest.Artifacts.Keys.OrderBy(k => k, StringComparer.Ordinal));
        throw new KeyNotFoundException(
            $"Unknown artifact '{artifactName}'. Available artifacts: {available}.");
    }
}
