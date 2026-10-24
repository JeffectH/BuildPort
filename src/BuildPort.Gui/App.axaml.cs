using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using BuildPort.Gui.Services;
using BuildPort.Gui.Views;

namespace BuildPort.Gui;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Task.Run(() => GuiSettingsStore.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
            UiText.Language = settings.Language;
            var window = new MainWindow();
            window.AttachViewModel(settings);
            desktop.MainWindow = window;

            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                {
                    Dispatcher.UIThread.Post(() => window.ViewModel.ReportUnhandledException(ex));
                }
            };

            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                Dispatcher.UIThread.Post(() => window.ViewModel.ReportUnhandledException(e.Exception));
                e.SetObserved();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
