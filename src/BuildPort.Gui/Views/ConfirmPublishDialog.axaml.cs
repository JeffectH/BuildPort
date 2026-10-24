using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class ConfirmPublishDialog : Window
{
    private readonly TextBlock _titleText;
    private readonly TextBlock _listHeaderText;
    private readonly ListBox _targetsList;
    private readonly TextBlock _noticeText;
    private readonly Button _confirmButton;
    private readonly Button _cancelButton;

    public ConfirmPublishDialog()
    {
        AvaloniaXamlLoader.Load(this);

        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _listHeaderText = this.FindControl<TextBlock>("ListHeaderText")!;
        _targetsList = this.FindControl<ListBox>("TargetsList")!;
        _noticeText = this.FindControl<TextBlock>("NoticeText")!;
        _confirmButton = this.FindControl<Button>("ConfirmButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _titleText.Text = UiText.ConfirmPublishTitle;

        Title = _titleText.Text;
        _listHeaderText.Text = UiText.ConfirmPublishListHeader;
        _noticeText.Text = UiText.ConfirmPublishIrreversibleNotice;
        _confirmButton.Content = UiText.ConfirmButton;
        _cancelButton.Content = UiText.CancelDialogButton;
        _confirmButton.Click += (_, _) => Close(true);
        _cancelButton.Click += (_, _) => Close(false);
    }

    public static async Task<bool> ShowAsync(Window owner, IReadOnlyList<string> targetNames)
    {
        var dialog = new ConfirmPublishDialog();
        dialog._targetsList.ItemsSource = targetNames;
        return await dialog.ShowDialog<bool>(owner);
    }
}
