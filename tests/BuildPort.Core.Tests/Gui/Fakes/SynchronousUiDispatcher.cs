using BuildPort.Gui.ViewModels;

namespace BuildPort.Core.Tests.Gui.Fakes;

public sealed class SynchronousUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}
