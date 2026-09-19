namespace BuildPort.Core.Targets;

public enum TargetStatus
{
    Succeeded,
    Failed,

    /// <summary>Not attempted: deselected, or blocked by an earlier failure it depends on.</summary>
    Skipped,
}

public sealed record TargetResult
{
    public required string TargetName { get; init; }

    public required TargetStatus Status { get; init; }

    public string? Message { get; init; }

    /// <summary>Direct download link, for targets that publish one. Flows into the release report.</summary>
    public string? PublicUrl { get; init; }

    public TimeSpan Duration { get; init; }

    public static TargetResult Success(string targetName, string? message = null, string? publicUrl = null)
        => new() { TargetName = targetName, Status = TargetStatus.Succeeded, Message = message, PublicUrl = publicUrl };

    public static TargetResult Failure(string targetName, string message)
        => new() { TargetName = targetName, Status = TargetStatus.Failed, Message = message };

    public static TargetResult Skipped(string targetName, string message)
        => new() { TargetName = targetName, Status = TargetStatus.Skipped, Message = message };
}
