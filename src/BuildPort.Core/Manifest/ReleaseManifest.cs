namespace BuildPort.Core.Manifest;

/// <summary>
/// The whole release in one file. Committed to the user's repository, so it carries
/// no secret values - only <see cref="Secrets.SecretRef"/> pointers.
/// </summary>
public sealed record ReleaseManifest
{
    /// <summary>Single source of truth for the version across every target.</summary>
    public required string Version { get; init; }

    public required string Game { get; init; }

    /// <summary>Build description template, e.g. "Update build to v{version}".</summary>
    public string Description { get; init; } = string.Empty;

    public required IReadOnlyDictionary<string, ArtifactDefinition> Artifacts { get; init; }

    public ValidationDefinition Validation { get; init; } = new();

    public required IReadOnlyList<TargetDefinition> Targets { get; init; }
}
