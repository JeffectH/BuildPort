using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using BuildPort.Core.Interaction;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;

namespace BuildPort.Gui.Views;

public sealed partial class MainWindow : Window
{
    private readonly Button _dismissErrorButton;

    private MainWindowViewModel? _viewModel;
    private bool _canClose;

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        _dismissErrorButton = this.FindControl<Button>("DismissErrorButton")!;
        _dismissErrorButton.Content = UiText.DismissErrorButton;
        Closing += OnClosing;
    }

    public void AttachViewModel(GuiSettings settings)
    {
        Width = settings.WindowWidth;
        Height = settings.WindowHeight;

        var dialogs = new GuiDialogs
        {
            PickFolder = PickFolderAsync,
            PickFile = PickFileAsync,
            CopyToClipboard = CopyToClipboardAsync,
            ConfirmUpload = targets => ConfirmPublishDialog.ShowAsync(this, targets),
            ConfirmCloseWhileBusy = () => ConfirmDialog.ShowAsync(this, UiText.ClosingWhileBusyTitle, UiText.ClosingWhileBusyMessage),
        };

        var viewModel = new MainWindowViewModel(settings, new AvaloniaUiDispatcher(), dialogs, ShowUserPromptAsync, new ToolInstaller());
        viewModel.RunFinished += () => _ = SaveSettingsAsync();

        _viewModel = viewModel;
        DataContext = viewModel;
    }

    public MainWindowViewModel ViewModel => _viewModel ?? throw new InvalidOperationException("AttachViewModel was not called.");

    private Task SaveSettingsAsync()
        => GuiSettingsStore.SaveAsync(ViewModel.Snapshot(Width, Height), CancellationToken.None);

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_canClose || _viewModel is null)
        {
            return;
        }

        e.Cancel = true;
        var proceed = await _viewModel.RequestCloseAsync();
        if (!proceed)
        {
            return;
        }

        await SaveSettingsAsync();

        _canClose = true;
        Close();
    }

    private async Task<string?> PickFolderAsync(string suggestedPath)
    {
        var startFolder = !string.IsNullOrEmpty(suggestedPath) && Directory.Exists(suggestedPath)
            ? await StorageProvider.TryGetFolderFromPathAsync(suggestedPath)
            : null;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<string?> PickFileAsync(string title, string pattern)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(pattern) { Patterns = [pattern] }],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task CopyToClipboardAsync(string text)
    {
        if (Clipboard is null)
        {
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(text));
        await Clipboard.SetDataAsync(data);
    }

    private Task<string?> ShowUserPromptAsync(UserPromptRequest request, CancellationToken cancellationToken)
        => PromptDialog.ShowAsync(
            this, $"[{request.TargetName}] {request.Title}", request.Message, request.IsSecret, cancellationToken);
}
