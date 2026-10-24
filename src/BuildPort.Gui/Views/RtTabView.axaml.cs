using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class RtTabView : UserControl
{
    public RtTabView() => AvaloniaXamlLoader.Load(this);
}
