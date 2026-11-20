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
    private readonly List<ProfileData> _profiles;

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
        RememberSecret = settings.RememberPassword;
        _username = settings.Username;

        _profiles = settings.Profiles is { Count: > 0 } profiles
            ? [.. profiles.Select(ProfileData.FromSettings)]
            : [ProfileData.FromSettings(new SteamProfileSettings
            {
                Name = DefaultProfileName,
                AppId = settings.AppId,
                DepotId = settings.DepotId,
                BuildFolder = settings.BuildFolder,
                Branch = settings.Branch,
                Branches = settings.Branches,
            })];

        ProfileNames = [.. _profiles.Select(p => p.Name)];
        var selected = _profiles.FirstOrDefault(p => string.Equals(p.Name, settings.SelectedProfile, StringComparison.OrdinalIgnoreCase))
            ?? _profiles[0];

        _appId = selected.AppId;
        _depotId = selected.DepotId;
        BuildFolder = selected.BuildFolder;
        BranchChoices = [];
        LoadBranches(selected.Branch, selected.Branches);
        _selectedProfileName = selected.Name;
    }

    public const string DefaultBranch = "default";

    public const string DefaultProfileName = SteamTabSettings.DefaultProfileName;

    /// <summary>One profile's saved fields, kept in sync with the bound fields while it is not selected.</summary>
    private sealed class ProfileData
    {
        public required string Name { get; set; }

        public string AppId { get; set; } = string.Empty;

        public string DepotId { get; set; } = string.Empty;

        public string BuildFolder { get; set; } = string.Empty;

        public string Branch { get; set; } = DefaultBranch;

        public List<string> Branches { get; set; } = [DefaultBranch];

        public static ProfileData FromSettings(SteamProfileSettings settings)
        {
            var branches = settings.Branches ?? [DefaultBranch];
            var branch = settings.Branches is null && string.IsNullOrWhiteSpace(settings.Branch)
                ? DefaultBranch
                : settings.Branch.Trim();
            return new ProfileData
            {
                Name = settings.Name,
                AppId = settings.AppId,
                DepotId = settings.DepotId,
                BuildFolder = settings.BuildFolder,
                Branch = branch,
                Branches = [.. branches.Where(b => !string.IsNullOrWhiteSpace(b)).Distinct(StringComparer.OrdinalIgnoreCase)],
            };
        }

        public SteamProfileSettings ToSettings() => new()
        {
            Name = Name,
            AppId = AppId,
            DepotId = DepotId,
            BuildFolder = BuildFolder,
            Branch = Branch,
            Branches = Branches,
        };
    }

    public ObservableCollection<string> ProfileNames { get; }

    [ObservableProperty]
    private string _selectedProfileName;

    [ObservableProperty]
    private string _newProfileName = string.Empty;

    partial void OnSelectedProfileNameChanging(string value)
    {
        // The bound fields still hold the profile we're leaving (SelectedProfileName hasn't changed yet).
        FlushCurrentProfile(SelectedProfileName);
    }

    partial void OnSelectedProfileNameChanged(string value)
    {
        var profile = _profiles.First(p => p.Name == value);
        AppId = profile.AppId;
        DepotId = profile.DepotId;
        BuildFolder = profile.BuildFolder;
        LoadBranches(profile.Branch, profile.Branches);
    }

    private void FlushCurrentProfile(string name)
    {
        var profile = _profiles.FirstOrDefault(p => p.Name == name);
        if (profile is null)
        {
            return;
        }

        profile.AppId = AppId;
        profile.DepotId = DepotId;
        profile.BuildFolder = BuildFolder;
        profile.Branch = Branch;
        profile.Branches = [.. BranchChoices.Skip(1)];
    }

    private void LoadBranches(string branch, IReadOnlyList<string> branches)
    {
        BranchChoices.Clear();
        BranchChoices.Add(UiText.NoBranchChoice);
        foreach (var b in branches)
        {
            BranchChoices.Add(b);
        }

        if (branch.Length > 0 && !BranchChoices.Contains(branch, StringComparer.OrdinalIgnoreCase))
        {
            BranchChoices.Add(branch);
        }

        SelectedChoice = branch.Length == 0
            ? UiText.NoBranchChoice
            : BranchChoices.First(b => string.Equals(b, branch, StringComparison.OrdinalIgnoreCase));
    }

    private bool CanRemoveProfile() => _profiles.Count > 1;

    [RelayCommand(CanExecute = nameof(CanRemoveProfile))]
    private void RemoveProfile()
    {
        var removed = SelectedProfileName;
        var index = ProfileNames.IndexOf(removed);
        _profiles.RemoveAll(p => p.Name == removed);
        ProfileNames.RemoveAt(index);
        SelectedProfileName = ProfileNames[Math.Min(index, ProfileNames.Count - 1)];
        RemoveProfileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void AddProfile()
    {
        var name = NewProfileName.Trim();
        if (name.Length == 0 || ProfileNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        _profiles.Add(new ProfileData { Name = name });
        ProfileNames.Add(name);
        NewProfileName = string.Empty;
        SelectedProfileName = name;
        RemoveProfileCommand.NotifyCanExecuteChanged();
    }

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

    /// <summary>The "do not publish" entry is text, so it is swapped for its translation and re-selected.</summary>
    public void RefreshLanguage(string previousNoBranchChoice)
    {
        var selected = SelectedChoice == previousNoBranchChoice ? UiText.NoBranchChoice : SelectedChoice;
        BranchChoices[0] = UiText.NoBranchChoice;
        SelectedChoice = selected;
    }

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
        => $"Steam: App ID {AppId.Trim()} / Depot ID {DepotId.Trim()}, v{version.Trim()}, {UiText.BranchWord} {(Branch.Length == 0 ? UiText.NoBranchChoice : Branch)}, {BuildFolder.Trim()}";

    public SteamTabSettings ToSettings()
    {
        FlushCurrentProfile(SelectedProfileName);
        return new()
        {
            Enabled = IncludeInAll,
            BuildFolder = BuildFolder,
            AppId = AppId,
            DepotId = DepotId,
            Branch = Branch,
            Branches = BranchChoices.Skip(1).ToList(),
            Username = Username,
            RememberPassword = RememberSecret,
            Profiles = [.. _profiles.Select(p => p.ToSettings())],
            SelectedProfile = SelectedProfileName,
        };
    }
}
