using BuildPort.Core.Interaction;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public sealed partial class VkTabViewModel : PlatformTabViewModel
{
    public VkTabViewModel(
        VkTabSettings settings,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
        : base("VK", "bstool.exe", dispatcher, dialogs, prompt, run)
    {
        IncludeInAll = settings.Enabled;
        BuildFolder = settings.BuildFolder;
        ToolPath = settings.BsToolPath;
        RememberSecret = settings.RememberToken;
        _assemblyFolder = settings.AssemblyFolder;
    }

    [ObservableProperty]
    private string _assemblyFolder;

    protected override string SecretKey => ManifestFactory.VkTokenKey;

    [RelayCommand]
    private async Task BrowseAssemblyFolder()
    {
        var picked = await PickFolderAsync(AssemblyFolder).ConfigureAwait(true);
        if (picked is not null)
        {
            AssemblyFolder = picked;
        }
    }

    protected override PlatformManifest BuildManifest(string version, string game)
        => ManifestFactory.CreateVk(version, game, ToSettings());

    protected override string? FindMissingField()
    {
        if (string.IsNullOrWhiteSpace(BuildFolder))
        {
            return UiText.BuildFolderRequired;
        }

        return string.IsNullOrWhiteSpace(AssemblyFolder) ? UiText.VkAssemblyRequired : null;
    }

    public override string DescribeUpload(string version)
        => $"VK Play: v{version.Trim()}, {BuildFolder.Trim()}";

    public VkTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        AssemblyFolder = AssemblyFolder,
        RememberToken = RememberSecret,
        BsToolPath = ToolPath,
    };
}
