namespace BuildPort.Core.Targets.Steam;

public sealed record SteamCmdOutcome(bool Succeeded, string? BuildId, string? ErrorDetail);
