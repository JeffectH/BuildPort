using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class ConfirmDialog : Window
{
    private readonly TextBlock _titleText;
    private readonly TextBlock _messageText;
    private readonly Button _yesButton;
    private readonly Button _noButton;

    public ConfirmDialog()
    {
        AvaloniaXamlLoader.Load(this);

        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _yesButton = this.FindControl<Button>("YesButton")!;
        _noButton = this.FindControl<Button>("NoButton")!;

        _yesButton.Content = UiText.YesButton;
        _noButton.Content = UiText.NoButton;
        _yesButton.Click += (_, _) => Close(true);
        _noButton.Click += (_, _) => Close(false);
    }

    public static async Task<bool> ShowAsync(Window owner, string title, string message)
    {
        var dialog = new ConfirmDialog();
        dialog._titleText.Text = title;
        dialog.Title = title;
        dialog._messageText.Text = message;
        return await dialog.ShowDialog<bool>(owner);
    }
}
