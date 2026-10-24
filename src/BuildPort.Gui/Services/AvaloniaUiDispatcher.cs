using Avalonia.Threading;
using BuildPort.Gui.ViewModels;

namespace BuildPort.Gui.Services;

public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
