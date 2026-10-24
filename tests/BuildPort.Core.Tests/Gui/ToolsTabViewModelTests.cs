using BuildPort.Core.Tools;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class ToolsTabViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "buildport-tools-tab-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static GuiDialogs Dialogs(string? pickedFolder = null, string? pickedFile = null) => new()
    {
        PickFolder = _ => Task.FromResult(pickedFolder),
        PickFile = (_, _) => Task.FromResult(pickedFile),
        CopyToClipboard = _ => Task.CompletedTask,
        ConfirmUpload = _ => Task.FromResult(true),
        ConfirmCloseWhileBusy = () => Task.FromResult(true),
    };

    [Fact]
    public async Task Install_PicksFolder_DownloadsThere_AndFillsInThePath()
    {
        var installer = new RecordingInstaller(Path.Combine(_root, "bstool", "bstool.exe"), warning: null);
        var tools = new ToolsTabViewModel(new ToolsSettings(), Dialogs(pickedFolder: _root), installer);

        await tools.BsTool.InstallCommand.ExecuteAsync(null);

        Assert.Equal((ToolRegistry.BsTool, _root), Assert.Single(installer.Calls));
        Assert.Equal(Path.Combine(_root, "bstool", "bstool.exe"), tools.BsTool.Path);
        Assert.Equal(tools.BsTool.Path, tools.PathFor(ToolRegistry.BsTool));
        Assert.False(tools.BsTool.IsError);
        Assert.Contains(UiText.ToolInstalled, tools.BsTool.Message);
        Assert.False(tools.BsTool.IsBusy);
    }

    [Fact]
    public async Task Install_FolderPickCancelled_DoesNothing()
    {
        var installer = new RecordingInstaller("unused", warning: null);
        var tools = new ToolsTabViewModel(new ToolsSettings(), Dialogs(pickedFolder: null), installer);

        await tools.BuildTool.InstallCommand.ExecuteAsync(null);

        Assert.Empty(installer.Calls);
        Assert.Equal(string.Empty, tools.BuildTool.Path);
    }

    [Fact]
    public async Task Install_Failure_IsShownOnTheRow_AndKeepsTheOldPath()
    {
        var installer = new RecordingInstaller(null, warning: null) { Failure = new InvalidOperationException("network down") };
        var tools = new ToolsTabViewModel(new ToolsSettings { BuildToolPath = @"C:\old\buildtool.exe" }, Dialogs(pickedFolder: _root), installer);

        await tools.BuildTool.InstallCommand.ExecuteAsync(null);

        Assert.True(tools.BuildTool.IsError);
        Assert.Contains("network down", tools.BuildTool.Message);
        Assert.Equal(@"C:\old\buildtool.exe", tools.BuildTool.Path);
        Assert.False(tools.BuildTool.IsBusy);
    }

    [Fact]
    public async Task Install_UnpinnedHashWarning_IsShownToTheUser()
    {
        var installer = new RecordingInstaller(Path.Combine(_root, "x.exe"), warning: "no pinned SHA-256, actual abc");
        var tools = new ToolsTabViewModel(new ToolsSettings(), Dialogs(pickedFolder: _root), installer);

        await tools.SteamCmd.InstallCommand.ExecuteAsync(null);

        Assert.Contains("no pinned SHA-256", tools.SteamCmd.Message);
    }

    [Fact]
    public async Task Browse_SetsThePath_AndStatusFollowsTheFile()
    {
        Directory.CreateDirectory(_root);
        var exe = Path.Combine(_root, "bstool.exe");
        await File.WriteAllTextAsync(exe, "x");
        var tools = new ToolsTabViewModel(new ToolsSettings(), Dialogs(pickedFile: exe), new RecordingInstaller(null, null));

        Assert.False(tools.BsTool.IsFound);
        await tools.BsTool.BrowseCommand.ExecuteAsync(null);

        Assert.True(tools.BsTool.IsFound);
        Assert.Equal(UiText.ToolFound, tools.BsTool.StatusText);
    }

    [Fact]
    public void ToSettings_RoundTripsThePaths()
    {
        var settings = new ToolsSettings { SteamCmdPath = "a", BsToolPath = "b", BuildToolPath = "c" };

        Assert.Equal(settings, new ToolsTabViewModel(settings, Dialogs(), new RecordingInstaller(null, null)).ToSettings());
    }

    [Theory]
    [InlineData(ToolRegistry.BsTool, "https://static.gc.vkplay.ru/guptools/win64.zip")]
    [InlineData(ToolRegistry.BuildTool, "https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows/buildtool-latest.zip")]
    public void Registry_KnowsTheVendorDownloadUrls(string toolId, string url)
    {
        var source = ToolRegistry.All[toolId].Sources["windows"];

        Assert.Equal(url, source.Url);
        Assert.Equal(ToolArchiveKind.Zip, source.ArchiveKind);
    }

    private sealed class RecordingInstaller(string? executablePath, string? warning) : IToolInstaller
    {
        public List<(string ToolId, string Parent)> Calls { get; } = [];

        public Exception? Failure { get; init; }

        public Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
        {
            Calls.Add((toolId, parentDirectory));
            return Failure is not null
                ? Task.FromException<ToolInstallResult>(Failure)
                : Task.FromResult(new ToolInstallResult(executablePath!, warning));
        }
    }
}
