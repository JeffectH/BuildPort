using BuildPort.Core.Interaction;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public sealed partial class RtTabViewModel : PlatformTabViewModel
{
    public RtTabViewModel(
        RtTabSettings settings,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
        : base("RT", "buildtool.exe", dispatcher, dialogs, prompt, run)
    {
        IncludeInAll = settings.Enabled;
        BuildFolder = settings.BuildFolder;
        ToolPath = settings.BuildToolPath;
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

    protected override PlatformManifest BuildManifest(string version, string game)
        => ManifestFactory.CreateRt(version, game, ToSettings());

    protected override string? FindMissingField()
        => string.IsNullOrWhiteSpace(BuildFolder) ? UiText.BuildFolderRequired : null;

    public override string DescribeUpload(string version)
        => $"RTGames: v{version.Trim()}, {BuildFolder.Trim()}";

    public RtTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        ArtifactsFolder = ArtifactsFolder,
        RememberToken = RememberSecret,
        BuildToolPath = ToolPath,
    };
}
