using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Interaction;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Targets;

/// <summary>Everything a target is allowed to touch. Targets own no state of their own.</summary>
public sealed class TargetContext
{
    public required ReleaseManifest Manifest { get; init; }

    public required TargetDefinition Definition { get; init; }

    /// <summary>Null when the target declares no artifact.</summary>
    public required ResolvedArtifact? Artifact { get; init; }

    public required ISecretResolver Secrets { get; init; }

    public required IProcessRunner Processes { get; init; }

    public required IToolProvider Tools { get; init; }

    public required IBuildPortLogger Logger { get; init; }

    /// <summary>Scratch directory for temporary files. Cleaned up by the pipeline.</summary>
    public required string WorkDirectory { get; init; }

    /// <summary>
    /// When true the target must describe exactly what it would do and touch nothing remote.
    /// </summary>
    public required bool DryRun { get; init; }

    /// <summary>Public URLs produced by targets that already ran, keyed by target name.</summary>
    public required IReadOnlyDictionary<string, string> PublishedUrls { get; init; }

    public string ManifestDirectory { get; init; } = Directory.GetCurrentDirectory();

    public string ResolvePath(string path)
        => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(ManifestDirectory, path));

    public IUserPrompt Prompt { get; init; } = NonInteractivePrompt.Instance;

    public IReleaseProgress Progress { get; init; } = NullReleaseProgress.Instance;
}
