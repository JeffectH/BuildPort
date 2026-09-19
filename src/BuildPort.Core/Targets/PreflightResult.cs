namespace BuildPort.Core.Targets;

/// <summary>
/// Outcome of checking one target before anything is uploaded. Every target is preflighted
/// first, so a missing token does not surface after twenty minutes of uploading elsewhere.
/// </summary>
public sealed record PreflightResult
{
    public required string TargetName { get; init; }

    /// <summary>Blocking problems. Any error anywhere stops the whole release.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Non-blocking problems, reported and then ignored.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Facts worth showing: resolved paths, sizes, detected SDK variant.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    public bool Succeeded => Errors.Count == 0;

    public static PreflightResult Ok(string targetName, params string[] details)
        => new() { TargetName = targetName, Details = details };

    public static PreflightResult Failed(string targetName, params string[] errors)
        => new() { TargetName = targetName, Errors = errors };
}
