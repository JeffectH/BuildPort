using BuildPort.Core.Interaction;
using BuildPort.Core.Tools;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public sealed partial class RtTabViewModel : PlatformTabViewModel
{
    public RtTabViewModel(
        RtTabSettings settings,
        ToolsTabViewModel tools,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
        : base("RT", ToolRegistry.BuildTool, tools, dispatcher, dialogs, prompt, run)
    {
        IncludeInAll = settings.Enabled;
        BuildFolder = settings.BuildFolder;
        RememberSecret = settings.RememberToken;
        _artifactsFolder = settings.ArtifactsFolder;
    }

    [ObservableProperty]
    private string _artifactsFolder;

    protected override string SecretKey => ManifestFactory.RtTokenKey;

    [RelayCommand]
    private async Task BrowseArtifactsFolder()
    {
        var picked = await PickFolderAsync(ArtifactsFolder).ConfigureAwait(true);
        if (picked is not null)
        {
            ArtifactsFolder = picked;
        }
    }

    [RelayCommand]
    private async Task CreateArtifactsFolder()
    {
        var created = await CreateFolderAsync(ArtifactsFolder, "BuildToolArtifacts").ConfigureAwait(true);
        if (created is not null)
        {
            ArtifactsFolder = created;
        }
    }

    protected override PlatformManifest BuildManifest(ReleaseInfo release)
        => ManifestFactory.CreateRt(release, ToSettings(), Tools.ToSettings());

    protected override string? FindMissingField()
    {
        if (string.IsNullOrWhiteSpace(BuildFolder))
        {
            return UiText.BuildFolderRequired;
        }

        return string.IsNullOrWhiteSpace(ToolPath) ? UiText.ToolPathRequired(UiText.ToolBuildTool) : null;
    }

    public override string DescribeUpload(string version)
        => $"RTGames: v{version.Trim()}, {BuildFolder.Trim()}";

    public RtTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        ArtifactsFolder = ArtifactsFolder,
        RememberToken = RememberSecret,
    };
}
