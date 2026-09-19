namespace BuildPort.Core.Manifest;

/// <summary>
/// One entry under <c>targets:</c>. Target-specific keys stay in <see cref="Settings"/> as raw
/// scalars so that a new platform can be configured without changing the manifest model.
/// </summary>
public sealed record TargetDefinition
{
    /// <summary>Which target implementation handles this entry: "steam", "sftp", "exec", ...</summary>
    public required string Type { get; init; }

    /// <summary>
    /// Unique name of this entry, so one manifest can hold two Steam targets (playtest and demo).
    /// Defaults to <see cref="Type"/> when the manifest omits it.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>Name of the artifact this target publishes. Absent for targets that need no artifact.</summary>
    public string? Artifact { get; init; }

    /// <summary>Remaining keys of the YAML mapping, unparsed.</summary>
    public required IReadOnlyDictionary<string, object?> Settings { get; init; }
}
