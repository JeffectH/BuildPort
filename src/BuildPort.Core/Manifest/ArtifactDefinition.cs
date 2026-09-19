namespace BuildPort.Core.Manifest;

public enum ArtifactKind
{
    /// <summary>A build folder handed to a platform tool as-is.</summary>
    Directory,

    /// <summary>A single existing file.</summary>
    File,

    /// <summary>A zip produced by BuildPort from another artifact.</summary>
    Zip,
}

/// <summary>One entry under <c>artifacts:</c> in the manifest.</summary>
public sealed record ArtifactDefinition
{
    /// <summary>Key of this artifact inside the manifest, used by targets to reference it.</summary>
    public required string Name { get; init; }

    public required ArtifactKind Kind { get; init; }

    /// <summary>Source path on disk. Required for Directory and File, absent for Zip.</summary>
    public string? Path { get; init; }

    /// <summary>Name of the artifact this one is derived from. Required for Zip.</summary>
    public string? From { get; init; }

    /// <summary>Output file name template for Zip, e.g. "{game}_{version}.zip".</summary>
    public string? FileNameTemplate { get; init; }
}
