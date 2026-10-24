using BuildPort.Core.Tests.Gui.Fakes;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class CreateFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "buildport-create-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private MainWindowViewModel CreateMain(List<string> pickerStarts, string? picked)
        => new(
            new GuiSettings(),
            new SynchronousUiDispatcher(),
            new GuiDialogs
            {
                PickFolder = start =>
                {
                    pickerStarts.Add(start);
                    return Task.FromResult(picked);
                },
                PickFile = (_, _) => Task.FromResult<string?>(null),
                CopyToClipboard = _ => Task.CompletedTask,
                ConfirmUpload = _ => Task.FromResult(true),
                ConfirmCloseWhileBusy = () => Task.FromResult(true),
            },
            (_, _) => Task.FromResult<string?>(null),
            new NoInstaller());

    [Fact]
    public async Task Vk_EmptyField_AsksWhereStartingNextToBuildFolder_AndCreatesAssembly()
    {
        var starts = new List<string>();
        var main = CreateMain(starts, picked: _root);
        main.Vk.BuildFolder = Path.Combine(_root, "builds", "vk") + Path.DirectorySeparatorChar;

        await main.Vk.CreateAssemblyFolderCommand.ExecuteAsync(null);

        var expected = Path.Combine(_root, "Assembly");
        Assert.True(Directory.Exists(expected));
        Assert.Equal(expected, main.Vk.AssemblyFolder);
        Assert.Equal(Path.Combine(_root, "builds"), Assert.Single(starts));
    }

    [Fact]
    public async Task ExistingBuildFolder_CreatesTheFolderBesideItWithoutAnyDialog()
    {
        var starts = new List<string>();
        var main = CreateMain(starts, picked: null);
        var build = Path.Combine(_root, "RT Games", "Game 0.8.26 RT");
        Directory.CreateDirectory(build);
        main.Rt.BuildFolder = build;
        main.Vk.BuildFolder = build;

        await main.Rt.CreateArtifactsFolderCommand.ExecuteAsync(null);
        await main.Vk.CreateAssemblyFolderCommand.ExecuteAsync(null);

        Assert.Equal(Path.Combine(_root, "RT Games", "BuildToolArtifacts"), main.Rt.ArtifactsFolder);
        Assert.Equal(Path.Combine(_root, "RT Games", "Assembly"), main.Vk.AssemblyFolder);
        Assert.True(Directory.Exists(main.Rt.ArtifactsFolder));
        Assert.True(Directory.Exists(main.Vk.AssemblyFolder));
        Assert.Empty(starts);
    }

    [Fact]
    public async Task Rt_TypedPath_IsCreatedAsIs_WithoutAskingForAFolder()
    {
        var starts = new List<string>();
        var main = CreateMain(starts, picked: null);
        var typed = Path.Combine(_root, "my", "artifacts");
        main.Rt.ArtifactsFolder = typed;

        await main.Rt.CreateArtifactsFolderCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(typed));
        Assert.Equal(typed, main.Rt.ArtifactsFolder);
        Assert.Empty(starts);
        Assert.Contains(main.Rt.LogLines, l => l.Text.Contains(UiText.FolderCreated));
    }

    [Fact]
    public async Task Rt_EmptyField_CreatesBuildToolArtifactsInThePickedFolder()
    {
        var main = CreateMain([], picked: _root);

        await main.Rt.CreateArtifactsFolderCommand.ExecuteAsync(null);

        Assert.Equal(Path.Combine(_root, "BuildToolArtifacts"), main.Rt.ArtifactsFolder);
        Assert.True(Directory.Exists(main.Rt.ArtifactsFolder));
    }

    [Fact]
    public async Task PickerCancelled_ChangesNothing()
    {
        var main = CreateMain([], picked: null);

        await main.Vk.CreateAssemblyFolderCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, main.Vk.AssemblyFolder);
    }

    [Fact]
    public async Task ExistingFolder_IsKept_AndReportedAsExisting()
    {
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "keep.txt"), "x");
        var main = CreateMain([], picked: null);
        main.Vk.AssemblyFolder = _root;

        await main.Vk.CreateAssemblyFolderCommand.ExecuteAsync(null);

        Assert.True(File.Exists(Path.Combine(_root, "keep.txt")));
        Assert.Contains(main.Vk.LogLines, l => l.Text.Contains(UiText.FolderAlreadyExists));
    }

    [Fact]
    public async Task InvalidPath_IsReportedOnTheTab_NotThrown()
    {
        var main = CreateMain([], picked: null);
        main.Rt.ArtifactsFolder = "bad|name?:folder";

        await main.Rt.CreateArtifactsFolderCommand.ExecuteAsync(null);

        Assert.Equal("bad|name?:folder", main.Rt.ArtifactsFolder);
        Assert.Contains(main.Rt.LogLines, l => l.Text.Contains(UiText.FolderCreateFailed));
        Assert.Equal(ReleaseResultKind.BlockedByPreflight, main.Rt.ResultKind);
    }

    private sealed class NoInstaller : IToolInstaller
    {
        public Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
