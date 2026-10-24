namespace BuildPort.Gui.ViewModels;

public interface IUiDispatcher
{
    void Post(Action action);
}
