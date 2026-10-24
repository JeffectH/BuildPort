using BuildPort.Core.Diagnostics;
using BuildPort.Core.Hosting;
using BuildPort.Core.Interaction;
using BuildPort.Core.Tools;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BuildPort.Gui.ViewModels;

public sealed partial class SteamTabViewModel : PlatformTabViewModel
{
    public SteamTabViewModel(
        SteamTabSettings settings,
        ToolsTabViewModel tools,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
        : base("Steam", ToolRegistry.SteamCmd, tools, dispatcher, dialogs, prompt, run)
    {
        IncludeInAll = settings.Enabled;
        BuildFolder = settings.BuildFolder;
        RememberSecret = settings.RememberPassword;

        // Assign the backing fields so the variant callbacks do not overwrite saved (possibly edited) IDs.
        _app = SteamVariants.Apps.Contains(settings.App) ? settings.App : SteamVariants.Apps[0];
        _platform = SteamVariants.Platforms.Contains(settings.Platform) ? settings.Platform : SteamVariants.Platforms[0];
        SteamVariants.TryResolve(_app, _platform, out var defaults);
        _appId = string.IsNullOrWhiteSpace(settings.AppId) ? defaults.AppId : settings.AppId;
        _depotId = string.IsNullOrWhiteSpace(settings.DepotId) ? defaults.DepotId : settings.DepotId;

        _branch = settings.Branch;
        _description = settings.Description;
        _username = settings.Username;
    }

    public IReadOnlyList<string> Apps => SteamVariants.Apps;

    public IReadOnlyList<string> Platforms => SteamVariants.Platforms;

    [ObservableProperty]
    private string _app;

    [ObservableProperty]
    private string _platform;

    [ObservableProperty]
    private string _appId;

    [ObservableProperty]
    private string _depotId;

    [ObservableProperty]
    private string _branch;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private string _username;

    protected override string SecretKey => ManifestFactory.SteamPasswordKey;

    protected override bool TrimSecret => false;

    partial void OnAppChanged(string value) => ApplyVariant(value, Platform);

    partial void OnPlatformChanged(string value) => ApplyVariant(App, value);

    private void ApplyVariant(string app, string platform)
    {
        if (SteamVariants.TryResolve(app, platform, out var ids))
        {
            AppId = ids.AppId;
            DepotId = ids.DepotId;
        }
    }

    /// <summary>
    /// Only steamcmd has a public download. The engine reports "not found" instead of fetching it,
    /// so with no path set we install it here, before the check runs.
    /// </summary>
    protected override async Task PrepareToolsAsync(ReleaseSession session, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(ToolPath)
            || await session.Tools.IsInstalledAsync(ToolRegistry.SteamCmd, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        AppendLogLine(LogLevel.Info, UiText.SteamCmdDownloading);
        var path = await session.Tools.GetToolPathAsync(ToolRegistry.SteamCmd, cancellationToken).ConfigureAwait(true);
        AppendLogLine(LogLevel.Info, $"steamcmd: {path}");
    }

    protected override PlatformManifest BuildManifest(string version, string game)
        => ManifestFactory.CreateSteam(version, game, ToSettings(), Tools.ToSettings());

    protected override string? FindMissingField()
    {
        if (string.IsNullOrWhiteSpace(BuildFolder))
        {
            return UiText.BuildFolderRequired;
        }

        if (string.IsNullOrWhiteSpace(Username))
        {
            return UiText.SteamUsernameRequired;
        }

        return string.IsNullOrWhiteSpace(AppId) || string.IsNullOrWhiteSpace(DepotId)
            ? UiText.SteamIdsRequired
            : null;
    }

    public override string DescribeUpload(string version)
        => $"Steam: {App} / {Platform}, v{version.Trim()}, {BuildFolder.Trim()}";

    public SteamTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        App = App,
        Platform = Platform,
        AppId = AppId,
        DepotId = DepotId,
        Branch = Branch,
        Description = Description,
        Username = Username,
        RememberPassword = RememberSecret,
    };
}
