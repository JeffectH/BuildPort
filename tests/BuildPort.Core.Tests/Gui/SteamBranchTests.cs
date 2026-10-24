using BuildPort.Core.Tests.Gui.Fakes;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class SteamBranchTests
{
    private sealed class NoInstaller : IToolInstaller
    {
        public Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static SteamTabViewModel CreateSteam(SteamTabSettings? settings = null)
        => new MainWindowViewModel(
            new GuiSettings { Steam = settings ?? new SteamTabSettings() },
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
            new NoInstaller()).Steam;

    [Fact]
    public void FreshSettings_StartWithDefaultBranchSelected()
    {
        var steam = CreateSteam();

        Assert.Equal("default", steam.Branch);
        Assert.Equal([UiText.NoBranchChoice, "default"], steam.BranchChoices);
    }

    [Fact]
    public void SettingsFromBeforeTheBranchList_WithEmptyBranch_AlsoGetDefault()
    {
        // Old gui-settings.json: Branch was written as "" and there was no Branches list.
        var steam = CreateSteam(new SteamTabSettings { Branch = string.Empty, Branches = null });

        Assert.Equal("default", steam.Branch);
    }

    [Fact]
    public void ADeliberateNoPublishChoice_IsKeptAcrossRestarts()
    {
        var steam = CreateSteam(new SteamTabSettings { Branch = string.Empty, Branches = ["default", "beta"] });

        Assert.Equal(string.Empty, steam.Branch);
        Assert.Equal(UiText.NoBranchChoice, steam.SelectedChoice);
    }

    [Fact]
    public void AddBranch_AppendsSelectsAndClearsTheInput()
    {
        var steam = CreateSteam();
        steam.NewBranch = "  playtest ";

        steam.AddBranchCommand.Execute(null);

        Assert.Equal("playtest", steam.Branch);
        Assert.Contains("playtest", steam.BranchChoices);
        Assert.Equal(string.Empty, steam.NewBranch);
        Assert.Equal(["default", "playtest"], steam.ToSettings().Branches);
        Assert.Equal("playtest", steam.ToSettings().Branch);
    }

    [Fact]
    public void AddBranch_Duplicate_SelectsTheExistingOneInsteadOfAddingAgain()
    {
        var steam = CreateSteam();
        steam.NewBranch = "DEFAULT";

        steam.AddBranchCommand.Execute(null);

        Assert.Equal(["default"], steam.BranchChoices.Skip(1));
        Assert.Equal("default", steam.Branch);
    }

    [Theory]
    [InlineData("two words")]
    [InlineData("quote\"d")]
    [InlineData("back\\slash")]
    public void AddBranch_InvalidName_IsRejectedWithAMessage(string name)
    {
        var steam = CreateSteam();
        steam.NewBranch = name;

        steam.AddBranchCommand.Execute(null);

        Assert.Single(steam.BranchChoices.Skip(1));
        Assert.Equal(UiText.BranchInvalid, steam.ResultSummary);
    }

    [Fact]
    public void RemoveBranch_DropsTheSelectedOne_AndSelectsANeighbour()
    {
        var steam = CreateSteam(new SteamTabSettings { Branch = "beta", Branches = ["default", "beta"] });

        steam.RemoveBranchCommand.Execute(null);

        Assert.Equal(["default"], steam.BranchChoices.Skip(1));
        Assert.Equal("default", steam.Branch);
    }

    [Fact]
    public void RemoveBranch_IsNotAvailableForTheNoPublishChoice()
    {
        var steam = CreateSteam(new SteamTabSettings { Branch = string.Empty, Branches = ["default"] });

        Assert.False(steam.RemoveBranchCommand.CanExecute(null));
    }

    [Fact]
    public void SelectedBranch_ReachesTheSteamTargetSettings()
    {
        var steam = CreateSteam(new SteamTabSettings { AppId = "1", DepotId = "2", Username = "u", BuildFolder = "x", Branch = "beta", Branches = ["default", "beta"] });

        var created = ManifestFactory.CreateSteam(new ReleaseInfo("1", "d", "g"), steam.ToSettings(), new ToolsSettings());

        Assert.Equal("beta", Assert.Single(created.Manifest.Targets).Settings["branch"]);
    }

    [Fact]
    public void ConfirmationLine_NamesTheBranch()
    {
        var steam = CreateSteam();

        Assert.Contains("default", steam.DescribeUpload("1.0"));
    }
}
