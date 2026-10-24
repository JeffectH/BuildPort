namespace BuildPort.Core.Targets.Steam;

public sealed record SteamBuildScript
{
    public required string AppId { get; init; }

    public required string DepotId { get; init; }

    public required string Description { get; init; }

    public required string ContentRoot { get; init; }

    public required string BuildOutput { get; init; }

    public string? Branch { get; init; }

    public IReadOnlyList<string> FileExclusions { get; init; } = [];
}
