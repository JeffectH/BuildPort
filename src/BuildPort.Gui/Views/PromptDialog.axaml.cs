using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class PromptDialog : Window
{
    private readonly TextBlock _titleText;
    private readonly TextBlock _messageText;
    private readonly TextBox _valueBox;
    private readonly Button _okButton;
    private readonly Button _cancelButton;

    public PromptDialog()
    {
        AvaloniaXamlLoader.Load(this);

        _titleText = this.FindControl<TextBlock>("TitleText")!;
        _messageText = this.FindControl<TextBlock>("MessageText")!;
        _valueBox = this.FindControl<TextBox>("ValueBox")!;
        _okButton = this.FindControl<Button>("OkButton")!;
        _cancelButton = this.FindControl<Button>("CancelButton")!;

        _okButton.Content = UiText.PromptOk;
        _cancelButton.Content = UiText.PromptCancel;
        _okButton.Click += (_, _) => Close(_valueBox.Text);
        _cancelButton.Click += (_, _) => Close(null);
        _valueBox.KeyDown += OnValueBoxKeyDown;
    }

    public static async Task<string?> ShowAsync(
        Window owner, string title, string message, bool isSecret, CancellationToken cancellationToken)
    {
        var dialog = new PromptDialog();
        dialog._titleText.Text = title;
        dialog.Title = title;
        dialog._messageText.Text = message;
        dialog._valueBox.PasswordChar = isSecret ? '*' : default;

        using var registration = cancellationToken.Register(() =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => dialog.Close(null)));

        return await dialog.ShowDialog<string?>(owner);
    }

    private void OnValueBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Close(_valueBox.Text);
        }
    }
}
