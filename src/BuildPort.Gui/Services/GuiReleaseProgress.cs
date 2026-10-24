using BuildPort.Core.Interaction;
using BuildPort.Core.Targets;

namespace BuildPort.Gui.Services;

public sealed class GuiReleaseProgress : IReleaseProgress
{
    public event Action<PreflightResult>? Preflighted;

    public event Action<string>? Started;

    public event Action<string, double>? Progressed;

    public event Action<TargetResult>? Finished;

    public void TargetPreflighted(PreflightResult result) => Preflighted?.Invoke(result);

    public void TargetStarted(string targetName) => Started?.Invoke(targetName);

    public void TargetProgress(string targetName, double fraction) => Progressed?.Invoke(targetName, fraction);

    public void TargetFinished(TargetResult result) => Finished?.Invoke(result);
}
