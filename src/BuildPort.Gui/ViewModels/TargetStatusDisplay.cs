namespace BuildPort.Gui.ViewModels;

public enum TargetStatusDisplay
{
    Waiting,
    Checking,
    Ready,
    PreflightFailed,
    Uploading,
    Succeeded,
    Failed,
    Skipped,
}

public static class TargetStatusDisplayText
{
    public static string ToDisplayText(this TargetStatusDisplay status) => status switch
    {
        TargetStatusDisplay.Waiting => UiText.StatusWaiting,
        TargetStatusDisplay.Checking => UiText.StatusChecking,
        TargetStatusDisplay.Ready => UiText.StatusReady,
        TargetStatusDisplay.PreflightFailed => UiText.StatusPreflightFailed,
        TargetStatusDisplay.Uploading => UiText.StatusUploading,
        TargetStatusDisplay.Succeeded => UiText.StatusSucceeded,
        TargetStatusDisplay.Failed => UiText.StatusFailed,
        TargetStatusDisplay.Skipped => UiText.StatusSkipped,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
