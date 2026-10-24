using System.Collections.ObjectModel;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Hosting;
using BuildPort.Core.Interaction;
using BuildPort.Core.Tools;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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

        _username = settings.Username;

        var branches = settings.Branches ?? [DefaultBranch];
        var branch = settings.Branches is null && string.IsNullOrWhiteSpace(settings.Branch)
            ? DefaultBranch
            : settings.Branch.Trim();
        BranchChoices = [UiText.NoBranchChoice, .. branches.Where(b => !string.IsNullOrWhiteSpace(b)).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (branch.Length > 0 && !BranchChoices.Contains(branch, StringComparer.OrdinalIgnoreCase))
        {
            BranchChoices.Add(branch);
        }

        _selectedChoice = branch.Length == 0
            ? UiText.NoBranchChoice
            : BranchChoices.First(b => string.Equals(b, branch, StringComparison.OrdinalIgnoreCase));
    }

    public const string DefaultBranch = "default";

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

    /// <summary>First entry is "do not publish"; the rest are the branches the user keeps.</summary>
    public ObservableCollection<string> BranchChoices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Branch))]
    [NotifyCanExecuteChangedFor(nameof(RemoveBranchCommand))]
    private string? _selectedChoice;

    [ObservableProperty]
    private string _newBranch = string.Empty;

    /// <summary>The branch to set live; empty uploads without publishing.</summary>
    public string Branch
        => string.IsNullOrEmpty(SelectedChoice) || SelectedChoice == UiText.NoBranchChoice ? string.Empty : SelectedChoice;

    [RelayCommand]
    private void AddBranch()
    {
        var name = NewBranch.Trim();
        if (name.Length == 0)
        {
            return;
        }

        if (name.Any(c => char.IsWhiteSpace(c) || c is '"' or '\\' or '\''))
        {
            SetResult(ReleaseResultKind.BlockedByPreflight, UiText.BranchInvalid);
            return;
        }

        var existing = BranchChoices.FirstOrDefault(b => string.Equals(b, name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            BranchChoices.Add(name);
            existing = name;
        }

        SelectedChoice = existing;
        NewBranch = string.Empty;
        SetResult(ReleaseResultKind.None, string.Empty);
    }

    private bool CanRemoveBranch() => !string.IsNullOrEmpty(SelectedChoice) && SelectedChoice != UiText.NoBranchChoice;

    [RelayCommand(CanExecute = nameof(CanRemoveBranch))]
    private void RemoveBranch()
    {
        var index = BranchChoices.IndexOf(SelectedChoice!);
        BranchChoices.RemoveAt(index);
        SelectedChoice = BranchChoices.Count > 1 ? BranchChoices[Math.Min(index, BranchChoices.Count - 1)] : UiText.NoBranchChoice;
    }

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

    protected override PlatformManifest BuildManifest(ReleaseInfo release)
        => ManifestFactory.CreateSteam(release, ToSettings(), Tools.ToSettings());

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
        => $"Steam: {App} / {Platform}, v{version.Trim()}, {UiText.BranchWord} {(Branch.Length == 0 ? UiText.NoBranchChoice : Branch)}, {BuildFolder.Trim()}";

    public SteamTabSettings ToSettings() => new()
    {
        Enabled = IncludeInAll,
        BuildFolder = BuildFolder,
        App = App,
        Platform = Platform,
        AppId = AppId,
        DepotId = DepotId,
        Branch = Branch,
        Branches = BranchChoices.Skip(1).ToList(),
        Username = Username,
        RememberPassword = RememberSecret,
    };
}
