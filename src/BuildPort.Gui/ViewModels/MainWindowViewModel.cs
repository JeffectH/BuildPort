using System.Collections.ObjectModel;
using System.ComponentModel;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Interaction;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IRunHost
{
    private readonly GuiDialogs _dialogs;

    public MainWindowViewModel(
        GuiSettings settings,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        Func<UserPromptRequest, CancellationToken, Task<string?>> showUserPrompt,
        IToolInstaller toolInstaller)
    {
        _dialogs = dialogs;
        _game = settings.Game;
        _version = settings.Version;
        _description = settings.Description;
        _language = settings.Language;

        var prompt = new GuiUserPrompt(showUserPrompt);
        Tools = new ToolsTabViewModel(settings.Tools, dialogs, toolInstaller);
        Steam = new SteamTabViewModel(settings.Steam, Tools, dispatcher, dialogs, prompt, NewRun("Steam"));
        Vk = new VkTabViewModel(settings.Vk, Tools, dispatcher, dialogs, prompt, NewRun("VK"));
        Rt = new RtTabViewModel(settings.Rt, Tools, dispatcher, dialogs, prompt, NewRun("RT"));
        Tabs = [Steam, Vk, Rt];

        foreach (var tab in Tabs)
        {
            tab.Host = this;
            tab.PropertyChanged += OnTabPropertyChanged;
        }

        foreach (var row in Tools.Rows)
        {
            row.PropertyChanged += (_, _) => OnPropertyChanged(nameof(AllToolsFound));
        }
    }

    public ToolsTabViewModel Tools { get; }

    public SteamTabViewModel Steam { get; }

    public VkTabViewModel Vk { get; }

    public RtTabViewModel Rt { get; }

    public IReadOnlyList<PlatformTabViewModel> Tabs { get; }

    /// <summary>Rows of the shared bottom panel; a platform appears when its first check or upload starts.</summary>
    public ObservableCollection<UploadRunViewModel> ActiveRuns { get; } = [];

    public bool HasActiveRuns => ActiveRuns.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FinalDescription))]
    private string _version;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FinalDescription))]
    private string _game;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FinalDescription))]
    private string _description;

    /// <summary>The description exactly as it will be sent, shown read-only so a typo in the template is visible.</summary>
    public string FinalDescription
        => new ReleaseInfo(Version, Description, Game).TryRenderDescription(out var text)
            ? text
            : $"{UiText.DescriptionInvalid} {text}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnglish), nameof(IsRussian))]
    private UiLanguage _language;

    /// <summary>
    /// Backs one of the two language toggles. Clicking the toggle that is already on would turn it off;
    /// that is refused and re-announced so the toggle stays on.
    /// </summary>
    public bool IsEnglish
    {
        get => Language == UiLanguage.English;
        set => PickLanguage(UiLanguage.English, value);
    }

    public bool IsRussian
    {
        get => Language == UiLanguage.Russian;
        set => PickLanguage(UiLanguage.Russian, value);
    }

    partial void OnLanguageChanged(UiLanguage value)
    {
        var previousNoBranchChoice = UiText.NoBranchChoice;
        UiText.Language = value;
        Loc.Refresh();

        Steam.RefreshLanguage(previousNoBranchChoice);
        foreach (var row in Tools.Rows)
        {
            row.RefreshLanguage();
        }

        foreach (var run in ActiveRuns)
        {
            run.RefreshLanguage();
        }

        OnPropertyChanged(nameof(FinalDescription));
    }

    private void PickLanguage(UiLanguage language, bool isChecked)
    {
        if (isChecked)
        {
            Language = language;
        }
        else
        {
            OnPropertyChanged(language == UiLanguage.English ? nameof(IsEnglish) : nameof(IsRussian));
        }
    }

    [ObservableProperty]
    private string _unhandledErrorMessage = string.Empty;

    public bool HasUnhandledError => !string.IsNullOrEmpty(UnhandledErrorMessage);

    public bool AllToolsFound => Tools.Rows.All(r => r.IsFound);

    public bool IsAnyBusy => Tabs.Any(t => t.IsBusy);

    partial void OnUnhandledErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasUnhandledError));

    public void ReportUnhandledException(Exception exception) => UnhandledErrorMessage = exception.ToString();

    [RelayCommand]
    private void DismissUnhandledError() => UnhandledErrorMessage = string.Empty;

    private bool CanUploadAll() => !IsAnyBusy && Tabs.Any(t => t.IncludeInAll);

    [RelayCommand(CanExecute = nameof(CanUploadAll))]
    private Task UploadAll() => RunAsync(Tabs.Where(t => t.IncludeInAll).ToList(), upload: true);

    private bool CanCancelAll() => IsAnyBusy;

    [RelayCommand(CanExecute = nameof(CanCancelAll))]
    private void CancelAll()
    {
        foreach (var tab in Tabs)
        {
            tab.CancelOperation();
        }
    }

    public GuiSettings Snapshot(double windowWidth, double windowHeight) => new()
    {
        WindowWidth = windowWidth,
        WindowHeight = windowHeight,
        Language = Language,
        Version = Version,
        Description = Description,
        Game = Game,
        Tools = Tools.ToSettings(),
        Steam = Steam.ToSettings(),
        Vk = Vk.ToSettings(),
        Rt = Rt.ToSettings(),
    };

    public async Task<bool> RequestCloseAsync()
    {
        if (!IsAnyBusy)
        {
            return true;
        }

        var proceed = await _dialogs.ConfirmCloseWhileBusy().ConfigureAwait(true);
        if (proceed)
        {
            CancelAll();
        }

        return proceed;
    }

    /// <summary>
    /// Checks every given tab at once; for an upload, stops if any check fails, asks for confirmation
    /// with a summary, then uploads all of them at once. Each tab runs on its own engine session.
    /// </summary>
    public async Task RunAsync(IReadOnlyList<PlatformTabViewModel> tabs, bool upload)
    {
        if (tabs.Count == 0 || tabs.Any(t => t.IsBusy))
        {
            return;
        }

        var release = new ReleaseInfo(Version, Description, Game);
        var tokens = new Dictionary<PlatformTabViewModel, CancellationToken>();
        foreach (var tab in tabs)
        {
            tokens[tab] = tab.BeginOperation();
            ShowRun(tab.Run);
        }

        try
        {
            var checks = await Task.WhenAll(tabs.Select(t => GuardAsync(t, async () => await t.CheckAsync(release, tokens[t]).ConfigureAwait(true), false)))
                .ConfigureAwait(true);

            if (!upload || checks.Any(ok => !ok))
            {
                return;
            }

            var confirmed = await _dialogs.ConfirmUpload(tabs.Select(t => t.DescribeUpload(release.Version)).ToList()).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }

            await Task.WhenAll(tabs.Select(t => GuardAsync(t, async () =>
            {
                await t.PublishAsync(tokens[t]).ConfigureAwait(true);
                return true;
            }, true))).ConfigureAwait(true);
        }
        finally
        {
            foreach (var tab in tabs)
            {
                tab.EndOperation();
            }

            RunFinished?.Invoke();
        }
    }

    /// <summary>Raised after every check or upload so the window can persist the form values.</summary>
    public event Action? RunFinished;

    /// <summary>
    /// UI boundary for one tab: a cancel or a failure is shown on that tab's row, log and result line,
    /// and never takes the other tabs' runs down with it.
    /// </summary>
    private static async Task<bool> GuardAsync(PlatformTabViewModel tab, Func<Task<bool>> action, bool publishing)
    {
        try
        {
            return await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            tab.Run.Status = TargetStatusDisplay.Skipped;
            tab.Run.Message = UiText.OperationCancelled;
            tab.SetResult(ReleaseResultKind.Partial, UiText.OperationCancelled);
            return false;
        }
        catch (Exception ex)
        {
            tab.AppendLogLine(LogLevel.Error, ex.ToString());
            tab.Run.Status = publishing ? TargetStatusDisplay.Failed : TargetStatusDisplay.PreflightFailed;
            tab.Run.Message = ex.Message;
            tab.SetResult(ReleaseResultKind.BlockedByPreflight, ex.Message);
            return false;
        }
    }

    private UploadRunViewModel NewRun(string platformName)
        => new(platformName, _dialogs.CopyToClipboard, DismissRun);

    private void ShowRun(UploadRunViewModel run)
    {
        if (!ActiveRuns.Contains(run))
        {
            ActiveRuns.Add(run);
            OnPropertyChanged(nameof(HasActiveRuns));
        }
    }

    private void DismissRun(UploadRunViewModel run)
    {
        if (run.IsFinished && ActiveRuns.Remove(run))
        {
            OnPropertyChanged(nameof(HasActiveRuns));
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlatformTabViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(IsAnyBusy));
            UploadAllCommand.NotifyCanExecuteChanged();
            CancelAllCommand.NotifyCanExecuteChanged();
        }
        else if (e.PropertyName is nameof(PlatformTabViewModel.IncludeInAll))
        {
            UploadAllCommand.NotifyCanExecuteChanged();
        }
    }
}
