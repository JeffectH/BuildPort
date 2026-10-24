using BuildPort.Core.Tests.Gui.Fakes;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class LanguageToggleTests
{
    private sealed class NoInstaller : IToolInstaller
    {
        public Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static MainWindowViewModel CreateMain(UiLanguage language)
        => new(
            new GuiSettings { Language = language },
            new SynchronousUiDispatcher(),
            new GuiDialogs
            {
                PickFolder = _ => Task.FromResult<string?>(null),
                PickFile = (_, _) => Task.FromResult<string?>(null),
                CopyToClipboard = _ => Task.CompletedTask,
                ConfirmUpload = _ => Task.FromResult(true),
                ConfirmCloseWhileBusy = () => Task.FromResult(true),
            },
            (_, _) => Task.FromResult<string?>(null),
            new NoInstaller());

    [Fact]
    public void PickingRussian_TurnsEnglishOffAndIsSaved()
    {
        var main = CreateMain(UiLanguage.English);

        main.IsRussian = true;

        Assert.True(main.IsRussian);
        Assert.False(main.IsEnglish);
        Assert.Equal(UiLanguage.Russian, main.Snapshot(1, 1).Language);
    }

    [Fact]
    public void UncheckingTheActiveToggle_KeepsItOn()
    {
        var main = CreateMain(UiLanguage.English);
        var announced = new List<string?>();
        main.PropertyChanged += (_, e) => announced.Add(e.PropertyName);

        main.IsEnglish = false;

        Assert.True(main.IsEnglish);
        Assert.Contains(nameof(MainWindowViewModel.IsEnglish), announced);
    }
}
