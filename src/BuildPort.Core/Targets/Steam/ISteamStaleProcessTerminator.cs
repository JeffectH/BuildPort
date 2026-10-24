namespace BuildPort.Core.Targets.Steam;

public interface ISteamStaleProcessTerminator
{
    IReadOnlyList<int> TerminateMatching(string executablePath);
}
