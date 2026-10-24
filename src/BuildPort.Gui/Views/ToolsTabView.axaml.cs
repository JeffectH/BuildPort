using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui.Views;

public sealed partial class ToolsTabView : UserControl
{
    public ToolsTabView() => AvaloniaXamlLoader.Load(this);
}
