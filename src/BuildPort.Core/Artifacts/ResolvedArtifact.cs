using BuildPort.Core.Manifest;

namespace BuildPort.Core.Artifacts;

/// <summary>An artifact after paths were resolved and any packaging was done.</summary>
public sealed record ResolvedArtifact
{
    public required string Name { get; init; }

    public required ArtifactKind Kind { get; init; }

    /// <summary>Absolute path to the directory or file that will be published.</summary>
    public required string Path { get; init; }

    public required long SizeBytes { get; init; }
}
