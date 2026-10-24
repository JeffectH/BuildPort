using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class SteamTabView : UserControl
{
    public SteamTabView() => AvaloniaXamlLoader.Load(this);
}
