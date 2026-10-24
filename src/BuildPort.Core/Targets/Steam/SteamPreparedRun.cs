namespace BuildPort.Core.Targets.Steam;

internal sealed record SteamPreparedRun(
    string Username,
    string UsernameDisplay,
    string? Password,
    string SteamCmdPath,
    SteamBuildScript Script);
