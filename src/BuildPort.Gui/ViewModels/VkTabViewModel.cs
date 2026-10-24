using BuildPort.Core.Interaction;
using BuildPort.Core.Tools;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public sealed partial class VkTabViewModel : PlatformTabViewModel
{
    public VkTabViewModel(
        VkTabSettings settings,
        ToolsTabViewModel tools,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
        : base("VK", ToolRegistry.BsTool, tools, dispatcher, dialogs, prompt, run)
    {
        IncludeInAll = settings.Enabled;
        BuildFolder = settings.BuildFolder;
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

    [RelayCommand]
    private async Task CreateAssemblyFolder()
    {
        var created = await CreateFolderAsync(AssemblyFolder, "Assembly").ConfigureAwait(true);
        if (created is not null)
        {
            AssemblyFolder = created;
        }
    }

    protected override PlatformManifest BuildManifest(ReleaseInfo release)
        => ManifestFactory.CreateVk(release, ToSettings(), Tools.ToSettings());

    protected override string? FindMissingField()
    {
        if (string.IsNullOrWhiteSpace(BuildFolder))
        {
            return UiText.BuildFolderRequired;
        }

        if (string.IsNullOrWhiteSpace(AssemblyFolder))
        {
            return UiText.VkAssemblyRequired;
        }

        return string.IsNullOrWhiteSpace(ToolPath) ? UiText.ToolPathRequired(UiText.ToolBsTool) : null;
    }

    public override string DescribeUpload(string version)
        => $"VK Play: v{version.Trim()}, {BuildFolder.Trim()}";

    public VkTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        AssemblyFolder = AssemblyFolder,
        RememberToken = RememberSecret,
    };
}
