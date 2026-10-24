using BuildPort.Core.Targets;

namespace BuildPort.Core.Interaction;

public interface IReleaseProgress
{
    void TargetPreflighted(PreflightResult result);

    void TargetStarted(string targetName);

    void TargetProgress(string targetName, double fraction);

    void TargetFinished(TargetResult result);
}

public sealed class NullReleaseProgress : IReleaseProgress
{
    public static NullReleaseProgress Instance { get; } = new();

    private NullReleaseProgress()
    {
    }

    public void TargetPreflighted(PreflightResult result)
    {
    }

    public void TargetStarted(string targetName)
    {
    }

    public void TargetProgress(string targetName, double fraction)
    {
    }

    public void TargetFinished(TargetResult result)
    {
    }
}
