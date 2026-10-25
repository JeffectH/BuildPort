using BuildPort.Core.Tools;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

/// <summary>One vendor tool on the «Инструменты» tab: where it is, and a button to download it.</summary>
public sealed partial class ToolRowViewModel : ObservableObject
{
    private readonly GuiDialogs _dialogs;
    private readonly IToolInstaller _installer;

    public ToolRowViewModel(
        string toolId,
        string label,
        string path,
        GuiDialogs dialogs,
        IToolInstaller installer)
    {
        ToolId = toolId;
        Label = label;
        FileName = ToolRegistry.All[toolId].ExecutableFileName;
        SourceUrl = ToolRegistry.All[toolId].Sources.TryGetValue("windows", out var source) ? source.Url : string.Empty;
        _path = path;
        _dialogs = dialogs;
        _installer = installer;
    }

    public string ToolId { get; }

    public string Label { get; }

    /// <summary>File name offered in the file picker.</summary>
    public string FileName { get; }

    /// <summary>Where "Установить" downloads from, shown so it is clear what will be fetched.</summary>
    public string SourceUrl { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFound))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string _path;

    public bool IsFound => !string.IsNullOrWhiteSpace(Path) && File.Exists(Path);

    public string StatusText => IsFound ? UiText.ToolFound : UiText.ToolNotFound;

    public void RefreshLanguage() => OnPropertyChanged(nameof(StatusText));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _isError;

    private bool CanInstall() => !IsBusy;

    [RelayCommand]
    private async Task Browse()
    {
        var picked = await _dialogs.PickFile(FileName, FileName).ConfigureAwait(true);
        if (picked is not null)
        {
            Path = picked;
            Message = string.Empty;
            IsError = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task Install()
    {
        var parent = await _dialogs.PickFolder(
            string.IsNullOrWhiteSpace(Path) ? string.Empty : System.IO.Path.GetDirectoryName(Path) ?? string.Empty)
            .ConfigureAwait(true);
        if (parent is null)
        {
            return;
        }

        IsBusy = true;
        IsError = false;
        Message = UiText.ToolDownloading;
        try
        {
            var result = await Task.Run(() => _installer.InstallAsync(ToolId, parent, CancellationToken.None)).ConfigureAwait(true);
            Path = result.ExecutablePath;
            Message = result.Warning is null
                ? $"{UiText.ToolInstalled} {System.IO.Path.GetDirectoryName(result.ExecutablePath)}"
                : $"{UiText.ToolInstalled} {System.IO.Path.GetDirectoryName(result.ExecutablePath)}. {result.Warning}";
        }
        catch (Exception ex)
        {
            // Shown on the row so a failed download is never mistaken for an installed tool.
            IsError = true;
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
