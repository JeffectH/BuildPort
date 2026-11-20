using BuildPort.Core.Targets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

/// <summary>One row of the shared bottom panel: the live state of one platform's check or upload.</summary>
public sealed partial class UploadRunViewModel : ObservableObject
{
    private readonly Func<string, Task> _copyToClipboard;
    private readonly Action<UploadRunViewModel> _dismiss;

    public UploadRunViewModel(string platformName, Func<string, Task> copyToClipboard, Action<UploadRunViewModel> dismiss)
    {
        PlatformName = platformName;
        _copyToClipboard = copyToClipboard;
        _dismiss = dismiss;
    }

    public string PlatformName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(IsProgressVisible))]
    [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))]
    [NotifyPropertyChangedFor(nameof(IsFinished))]
    private TargetStatusDisplay _status = TargetStatusDisplay.Waiting;

    public string StatusText => Status.ToDisplayText();

    public void RefreshLanguage() => OnPropertyChanged(nameof(StatusText));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    private double? _progressFraction;

    public string ProgressText => ProgressFraction is { } fraction ? $"{Math.Round(fraction * 100)}%" : string.Empty;

    public bool IsProgressVisible => Status is TargetStatusDisplay.Checking or TargetStatusDisplay.Uploading;

    public bool IsProgressIndeterminate => ProgressFraction is null && IsProgressVisible;

    public bool IsFinished => Status is TargetStatusDisplay.Succeeded
        or TargetStatusDisplay.Failed
        or TargetStatusDisplay.PreflightFailed
        or TargetStatusDisplay.Skipped
        or TargetStatusDisplay.Ready;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPublicUrl))]
    private string? _publicUrl;

    public bool HasPublicUrl => !string.IsNullOrEmpty(PublicUrl);

    public void ResetForRun()
    {
        Status = TargetStatusDisplay.Waiting;
        ProgressFraction = null;
        Message = string.Empty;
        PublicUrl = null;
    }

    public void ApplyChecking() => Status = TargetStatusDisplay.Checking;

    public void ApplyPreflight(PreflightResult result)
    {
        if (result.Succeeded)
        {
            Status = TargetStatusDisplay.Ready;
            Message = string.Join(" ", result.Warnings);
        }
        else
        {
            Status = TargetStatusDisplay.PreflightFailed;
            Message = string.Join(" ", result.Errors);
        }
    }

    public void ApplyStarted() => Status = TargetStatusDisplay.Uploading;

    public void ApplyProgress(double fraction) => ProgressFraction = fraction;

    public void ApplyFinished(TargetResult result)
    {
        Status = result.Status switch
        {
            TargetStatus.Succeeded => TargetStatusDisplay.Succeeded,
            TargetStatus.Failed => TargetStatusDisplay.Failed,
            TargetStatus.Skipped => TargetStatusDisplay.Skipped,
            _ => throw new ArgumentOutOfRangeException(nameof(result)),
        };
        Message = result.Message ?? string.Empty;
        PublicUrl = result.PublicUrl;
        ProgressFraction = 1.0;
    }

    [RelayCommand]
    private Task CopyLink() => HasPublicUrl ? _copyToClipboard(PublicUrl!) : Task.CompletedTask;

    [RelayCommand]
    private void Dismiss() => _dismiss(this);
}
