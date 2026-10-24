using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using BuildPort.Gui.ViewModels;

namespace BuildPort.Gui.Views;

/// <summary>Action buttons, result line and log of one platform tab.</summary>
public sealed partial class PlatformFooterView : UserControl
{
    private readonly ScrollViewer _logScrollViewer;
    private PlatformTabViewModel? _viewModel;

    public PlatformFooterView()
    {
        AvaloniaXamlLoader.Load(this);

        var copyLogButton = this.FindControl<Button>("CopyLogButton")!;
        var clearLogButton = this.FindControl<Button>("ClearLogButton")!;
        _logScrollViewer = this.FindControl<ScrollViewer>("LogScrollViewer")!;

        copyLogButton.Content = UiText.LogCopyButton;
        clearLogButton.Content = UiText.LogClearButton;
        copyLogButton.Click += OnCopyLogClicked;
        clearLogButton.Click += (_, _) => _viewModel?.LogLines.Clear();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;
        }

        _viewModel = DataContext as PlatformTabViewModel;

        if (_viewModel is not null)
        {
            _viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        }
    }

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => _logScrollViewer.ScrollToEnd();

    private async void OnCopyLogClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (_viewModel is null || clipboard is null)
        {
            return;
        }

        var text = string.Join(Environment.NewLine, _viewModel.LogLines.Select(l => l.Text));
        var data = new Avalonia.Input.DataTransfer();
        data.Add(Avalonia.Input.DataTransferItem.CreateText(text));
        await clipboard.SetDataAsync(data);
    }
}
