using BuildPort.Core.Interaction;
using BuildPort.Core.Targets;
using BuildPort.Core.Targets.Steam;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Tests.Targets.Steam;

internal sealed class FakeSteamToolProvider : IToolProvider
{
    public bool Installed { get; set; } = true;

    public string Path { get; set; } = "C:/steamcmd/steamcmd.exe";

    public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
        => Task.FromResult(Path);

    public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
        => Task.FromResult(Installed);
}

internal sealed class FakeUserPrompt : IUserPrompt
{
    public bool IsInteractive { get; set; } = true;

    public string? CodeToReturn { get; set; }

    public int RequestCount { get; private set; }

    public Task<string?> RequestAsync(UserPromptRequest request, CancellationToken cancellationToken)
    {
        RequestCount++;
        return Task.FromResult(CodeToReturn);
    }
}

internal sealed class RecordingReleaseProgress : IReleaseProgress
{
    public List<(string TargetName, double Fraction)> ProgressReports { get; } = [];

    public void TargetPreflighted(PreflightResult result)
    {
    }

    public void TargetStarted(string targetName)
    {
    }

    public void TargetProgress(string targetName, double fraction) => ProgressReports.Add((targetName, fraction));

    public void TargetFinished(TargetResult result)
    {
    }
}

internal sealed class FakeSteamStaleProcessTerminator : ISteamStaleProcessTerminator
{
    public List<string> RequestedPaths { get; } = [];

    public IReadOnlyList<int> TerminateMatching(string executablePath)
    {
        RequestedPaths.Add(executablePath);
        return [];
    }
}
