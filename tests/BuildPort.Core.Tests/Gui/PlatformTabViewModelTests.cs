using System.Text.Json;
using BuildPort.Core.Tests.Gui.Fakes;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class PlatformTabViewModelTests
{
    private static GuiDialogs Dialogs() => new()
    {
        PickFolder = _ => Task.FromResult<string?>(null),
        PickFile = (_, _) => Task.FromResult<string?>(null),
        CopyToClipboard = _ => Task.CompletedTask,
        ConfirmUpload = _ => Task.FromResult(true),
        ConfirmCloseWhileBusy = () => Task.FromResult(true),
    };

    private static MainWindowViewModel CreateMain(GuiSettings? settings = null)
        => new(
            settings ?? new GuiSettings(),
            new SynchronousUiDispatcher(),
            Dialogs(),
            (_, _) => Task.FromResult<string?>(null),
            new FakeToolInstaller());

    [Fact]
    public void WhileBusy_ValidateAndUploadAreNotExecutable_CancelIs()
    {
        var tab = CreateMain().Steam;

        tab.BeginOperation();

        Assert.False(tab.ValidateCommand.CanExecute(null));
        Assert.False(tab.UploadCommand.CanExecute(null));
        Assert.True(tab.CancelCommand.CanExecute(null));

        tab.EndOperation();

        Assert.True(tab.ValidateCommand.CanExecute(null));
        Assert.False(tab.CancelCommand.CanExecute(null));
    }

    [Fact]
    public void Validate_AsksTheHostToCheckWithoutUploading()
    {
        var host = new RecordingHost();
        var tab = CreateMain().Vk;
        tab.Host = host;

        tab.ValidateCommand.Execute(null);

        Assert.Equal([(tab, false)], host.Calls);
    }

    [Fact]
    public void Upload_AsksTheHostToUploadOnlyThisTab()
    {
        var host = new RecordingHost();
        var tab = CreateMain().Rt;
        tab.Host = host;

        tab.UploadCommand.Execute(null);

        Assert.Equal([(tab, true)], host.Calls);
    }

    [Fact]
    public async Task Check_WithoutVersion_FailsBeforeAnySessionIsOpened()
    {
        var tab = CreateMain().Rt;
        tab.BuildFolder = @"C:\anything";

        var ok = await tab.CheckAsync(new ReleaseInfo("  ", "d", "game"), CancellationToken.None);

        Assert.False(ok);
        Assert.Equal(TargetStatusDisplay.PreflightFailed, tab.Run.Status);
        Assert.Contains(UiText.VersionRequired, tab.Run.Message);
        Assert.Contains(tab.LogLines, l => l.Text.Contains(UiText.VersionRequired));
    }

    [Fact]
    public async Task Check_WithoutBuildFolder_FailsWithClearMessage()
    {
        var tab = CreateMain().Vk;

        var ok = await tab.CheckAsync(new ReleaseInfo("1.0", "d", "game"), CancellationToken.None);

        Assert.False(ok);
        Assert.Contains(UiText.BuildFolderRequired, tab.Run.Message);
    }

    [Fact]
    public async Task Check_WithBrokenDescriptionTemplate_FailsAndSaysWhy()
    {
        var tab = CreateMain().Steam;
        tab.BuildFolder = "anything";
        tab.Username = "u";

        var ok = await tab.CheckAsync(new ReleaseInfo("1.0", "oops {version", "game"), CancellationToken.None);

        Assert.False(ok);
        Assert.Contains(UiText.DescriptionInvalid, tab.Run.Message);
    }

    [Fact]
    public void FinalDescription_FollowsVersionAndTemplate_AndShowsTemplateErrors()
    {
        var main = CreateMain();
        main.Version = "0.8.26";
        main.Description = "Update build to v{version}";
        Assert.Equal("Update build to v0.8.26", main.FinalDescription);

        main.Version = "0.9";
        Assert.Equal("Update build to v0.9", main.FinalDescription);

        main.Description = "bad {";
        Assert.StartsWith(UiText.DescriptionInvalid, main.FinalDescription);
    }

    [Fact]
    public void UploadAll_IsDisabledWhenNoTabIsIncluded()
    {
        var main = CreateMain();
        Assert.True(main.UploadAllCommand.CanExecute(null));

        main.Steam.IncludeInAll = false;
        main.Vk.IncludeInAll = false;
        Assert.True(main.UploadAllCommand.CanExecute(null));

        main.Rt.IncludeInAll = false;
        Assert.False(main.UploadAllCommand.CanExecute(null));
    }

    [Fact]
    public void UploadAll_IsDisabledWhileAnyTabIsBusy()
    {
        var main = CreateMain();

        main.Vk.BeginOperation();

        Assert.False(main.UploadAllCommand.CanExecute(null));
        Assert.True(main.CancelAllCommand.CanExecute(null));
        Assert.True(main.IsAnyBusy);
    }

    [Fact]
    public void Snapshot_KeepsFormValuesAndNeverTheTypedSecret()
    {
        var main = CreateMain();
        main.Version = "0.9";
        main.Steam.SecretValue = "hunter2";
        main.Steam.BuildFolder = @"C:\steam";

        var snapshot = main.Snapshot(1000, 700);

        Assert.Equal("0.9", snapshot.Version);
        Assert.Equal(@"C:\steam", snapshot.Steam.BuildFolder);
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(snapshot));
    }

    [Fact]
    public void SteamTab_StartsWithoutIds_AndSavedIdsSurviveStartup()
    {
        var fresh = CreateMain(new GuiSettings()).Steam;
        Assert.Equal(string.Empty, fresh.AppId);
        Assert.Equal(string.Empty, fresh.DepotId);

        var saved = new GuiSettings
        {
            Steam = new SteamTabSettings { AppId = "111", DepotId = "222" },
        };
        var tab = CreateMain(saved).Steam;

        Assert.Equal("111", tab.AppId);
        Assert.Equal("222", tab.DepotId);
    }

    [Fact]
    public void Game_StartsEmpty_FillsTheDescription_AndIsSaved()
    {
        var main = CreateMain(new GuiSettings { Version = "1.0", Description = "{game} {version}" });
        Assert.Equal(string.Empty, main.Game);

        main.Game = "Test Game";

        Assert.Equal("Test Game 1.0", main.FinalDescription);
        Assert.Equal("Test Game", main.Snapshot(800, 600).Game);
    }

    private sealed class FakeToolInstaller : IToolInstaller
    {
        public Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class RecordingHost : IRunHost
    {
        public List<(PlatformTabViewModel Tab, bool Upload)> Calls { get; } = [];

        public Task RunAsync(IReadOnlyList<PlatformTabViewModel> tabs, bool upload)
        {
            Calls.AddRange(tabs.Select(t => (t, upload)));
            return Task.CompletedTask;
        }
    }
}
