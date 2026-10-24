namespace BuildPort.Gui.Services;

/// <summary>Everything the view models need from the window, passed as delegates so they stay testable.</summary>
public sealed class GuiDialogs
{
    /// <summary>Asks for a folder. Argument: the folder to start in (may be empty).</summary>
    public required Func<string, Task<string?>> PickFolder { get; init; }

    /// <summary>Asks for a file. Arguments: dialog title, file pattern such as "steamcmd.exe".</summary>
    public required Func<string, string, Task<string?>> PickFile { get; init; }

    public required Func<string, Task> CopyToClipboard { get; init; }

    /// <summary>Shows what is about to be uploaded; true when the user confirms.</summary>
    public required Func<IReadOnlyList<string>, Task<bool>> ConfirmUpload { get; init; }

    /// <summary>Asked when the window is closed during an upload; true to cancel it and close.</summary>
    public required Func<Task<bool>> ConfirmCloseWhileBusy { get; init; }
}
