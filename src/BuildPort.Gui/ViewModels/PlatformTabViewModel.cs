using System.Collections.ObjectModel;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Hosting;
using BuildPort.Core.Interaction;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Secrets;
using BuildPort.Gui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuildPort.Gui.ViewModels;

public enum ReleaseResultKind
{
    None,
    FullySucceeded,
    Partial,
    BlockedByPreflight,
}

/// <summary>Starts a check or upload for one or several tabs; implemented by the main window view model.</summary>
public interface IRunHost
{
    Task RunAsync(IReadOnlyList<PlatformTabViewModel> tabs, bool upload);
}

/// <summary>
/// One platform tab: its form fields, its own log, and its own engine session. The shared
/// orchestration (confirm dialog, running several tabs at once) lives in <see cref="MainWindowViewModel"/>.
/// </summary>
public abstract partial class PlatformTabViewModel : ObservableObject
{
    private const int MaxLogLines = 5000;

    private readonly IUiDispatcher _dispatcher;
    private readonly GuiDialogs _dialogs;
    private readonly IUserPrompt _prompt;
    private readonly string _toolId;

    private ReleaseSession? _session;
    private PublishPlan? _plan;
    private CancellationTokenSource? _cts;

    protected PlatformTabViewModel(
        string displayName,
        string toolId,
        ToolsTabViewModel tools,
        IUiDispatcher dispatcher,
        GuiDialogs dialogs,
        IUserPrompt prompt,
        UploadRunViewModel run)
    {
        DisplayName = displayName;
        _toolId = toolId;
        Tools = tools;
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _prompt = prompt;
        Run = run;
    }

    public IRunHost? Host { get; set; }

    public string DisplayName { get; }

    /// <summary>The shared «Инструменты» tab; every platform reads its vendor tool path from there.</summary>
    protected ToolsTabViewModel Tools { get; }

    protected string ToolPath => Tools.PathFor(_toolId);

    public UploadRunViewModel Run { get; }

    public ObservableCollection<LogLineViewModel> LogLines { get; } = [];

    [ObservableProperty]
    private bool _includeInAll = true;

    [ObservableProperty]
    private string _buildFolder = string.Empty;

    /// <summary>The password or token typed for this run. Never persisted by the settings store.</summary>
    [ObservableProperty]
    private string _secretValue = string.Empty;

    [ObservableProperty]
    private bool _rememberSecret = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand))]
    [NotifyCanExecuteChangedFor(nameof(UploadCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private ReleaseResultKind _resultKind = ReleaseResultKind.None;

    [ObservableProperty]
    private string _resultSummary = string.Empty;

    protected abstract string SecretKey { get; }

    /// <summary>Tokens are pasted and often carry a stray newline; a Steam password may not be altered.</summary>
    protected virtual bool TrimSecret => true;

    protected abstract PlatformManifest BuildManifest(ReleaseInfo release);

    /// <summary>Why this tab cannot run yet (a required field is empty), or null when it can.</summary>
    protected abstract string? FindMissingField();

    private static string? FindReleaseProblem(ReleaseInfo release)
    {
        if (string.IsNullOrWhiteSpace(release.Version))
        {
            return UiText.VersionRequired;
        }

        return release.TryRenderDescription(out var text) ? null : $"{UiText.DescriptionInvalid} {text}";
    }

    /// <summary>Hook for tabs whose vendor tool can be fetched automatically; runs after the session opens.</summary>
    protected virtual Task PrepareToolsAsync(ReleaseSession session, CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <summary>One line for the confirmation dialog: what goes where.</summary>
    public abstract string DescribeUpload(string version);

    private bool CanStart() => !IsBusy;

    private bool CanCancel() => IsBusy;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Validate() => Host?.RunAsync([this], upload: false) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Upload() => Host?.RunAsync([this], upload: true) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private async Task BrowseBuildFolder()
    {
        var picked = await _dialogs.PickFolder(BuildFolder).ConfigureAwait(true);
        if (picked is not null)
        {
            BuildFolder = picked;
        }
    }

    protected Task<string?> PickFolderAsync(string current) => _dialogs.PickFolder(current);

    /// <summary>
    /// Creates a helper folder (assembly, artifacts). A path already typed is created as is. Otherwise, when the
    /// build folder exists, the folder is created right next to it with no dialog; when it does not, the user is
    /// asked where. Returns the folder to put in the field, or null when cancelled or failed (failures go to the
    /// tab log).
    /// </summary>
    protected async Task<string?> CreateFolderAsync(string current, string defaultName)
    {
        var target = current.Trim();
        if (target.Length == 0)
        {
            var buildFolder = BuildFolder.Trim().TrimEnd('\\', '/');
            var beside = buildFolder.Length > 0 && Directory.Exists(buildFolder) ? Path.GetDirectoryName(buildFolder) : null;
            if (!string.IsNullOrEmpty(beside))
            {
                target = Path.Combine(beside, defaultName);
            }
            else
            {
                var start = buildFolder.Length > 0 ? Path.GetDirectoryName(buildFolder) ?? string.Empty : string.Empty;
                var parent = await _dialogs.PickFolder(start).ConfigureAwait(true);
                if (parent is null)
                {
                    return null;
                }

                target = Path.Combine(parent, defaultName);
            }
        }

        try
        {
            var existed = Directory.Exists(target);
            Directory.CreateDirectory(target);
            AppendLogLine(LogLevel.Info, $"{(existed ? UiText.FolderAlreadyExists : UiText.FolderCreated)} {target}");
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A bad path typed by the user: say so on the tab rather than failing silently.
            AppendLogLine(LogLevel.Error, $"{UiText.FolderCreateFailed} {target}: {ex.Message}");
            SetResult(ReleaseResultKind.BlockedByPreflight, $"{UiText.FolderCreateFailed} {ex.Message}");
            return null;
        }
    }

    /// <summary>Called by the host before a run; returns the token that cancels it.</summary>
    public CancellationToken BeginOperation()
    {
        _cts = new CancellationTokenSource();
        IsBusy = true;
        ResultKind = ReleaseResultKind.None;
        ResultSummary = string.Empty;
        return _cts.Token;
    }

    public void EndOperation()
    {
        IsBusy = false;
        _cts?.Dispose();
        _cts = null;
    }

    public void CancelOperation() => _cts?.Cancel();

    public void SetResult(ReleaseResultKind kind, string summary)
    {
        ResultKind = kind;
        ResultSummary = summary;
    }

    /// <summary>
    /// Builds a fresh session for this tab and runs the engine's preflight (build checks, tool, credentials).
    /// Returns true when an upload could start.
    /// </summary>
    public async Task<bool> CheckAsync(ReleaseInfo release, CancellationToken cancellationToken)
    {
        Run.ResetForRun();
        Run.ApplyChecking();

        var problem = FindReleaseProblem(release) ?? FindMissingField();
        if (problem is not null)
        {
            Run.Status = TargetStatusDisplay.PreflightFailed;
            Run.Message = problem;
            AppendLogLine(LogLevel.Error, problem);
            SetResult(ReleaseResultKind.BlockedByPreflight, UiText.ValidationFailed);
            return false;
        }

        var manifest = BuildManifest(release);
        var typedSecret = TrimSecret ? SecretValue.Trim() : SecretValue;

        // A typed value is always usable for this run; "remember" only additionally persists it.
        var transientSecrets = new Dictionary<string, string>();
        if (typedSecret.Length > 0)
        {
            transientSecrets[SecretKey] = typedSecret;
        }

        if (_session is not null)
        {
            await _session.DisposeAsync().ConfigureAwait(true);
        }

        _session = await Task.Run(() => OpenSession(manifest, transientSecrets), cancellationToken).ConfigureAwait(true);

        if (typedSecret.Length > 0 && RememberSecret)
        {
            await RememberSecretAsync(typedSecret, cancellationToken).ConfigureAwait(true);
        }

        await PrepareToolsAsync(_session, cancellationToken).ConfigureAwait(true);

        _plan = ReleaseOperations.BuildPlan(_session, [manifest.TargetName]);

        var result = await Task.Run(() => ReleaseOperations.PreflightAsync(_session, _plan, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        foreach (var preflightResult in result.Results)
        {
            Run.ApplyPreflight(preflightResult);
        }

        SetResult(
            result.CanContinue ? ReleaseResultKind.None : ReleaseResultKind.BlockedByPreflight,
            result.CanContinue ? UiText.ValidationSucceeded : UiText.ValidationFailed);
        return result.CanContinue;
    }

    /// <summary>Uploads using the session prepared by <see cref="CheckAsync"/>.</summary>
    public async Task PublishAsync(CancellationToken cancellationToken)
    {
        if (_session is null || _plan is null)
        {
            throw new InvalidOperationException("CheckAsync must succeed before PublishAsync.");
        }

        var session = _session;
        var plan = _plan;
        var report = await Task.Run(() => ReleaseOperations.PublishAsync(session, plan, dryRun: false, cancellationToken), CancellationToken.None)
            .ConfigureAwait(true);
        await ReleaseOperations.SaveReportAsync(session, report, CancellationToken.None).ConfigureAwait(true);

        if (report.BlockedByPreflight)
        {
            SetResult(ReleaseResultKind.BlockedByPreflight, UiText.ResultBlockedByPreflight);
        }
        else if (report.FullySucceeded)
        {
            SetResult(ReleaseResultKind.FullySucceeded, UiText.ResultTabSucceeded);
        }
        else
        {
            SetResult(ReleaseResultKind.Partial, UiText.ResultTabFailed);
        }
    }

    private ReleaseSession OpenSession(PlatformManifest manifest, IReadOnlyDictionary<string, string> transientSecrets)
    {
        var progress = new GuiReleaseProgress();
        progress.Started += _ => _dispatcher.Post(Run.ApplyStarted);
        progress.Progressed += (_, fraction) => _dispatcher.Post(() => Run.ApplyProgress(fraction));
        progress.Finished += result => _dispatcher.Post(() => Run.ApplyFinished(result));

        var options = new ReleaseSessionOptions
        {
            CreateLogger = redactor =>
            {
                var logger = new GuiBuildPortLogger(redactor);
                logger.LineLogged += (level, text) => _dispatcher.Post(() => AppendLogLine(level, text));
                return logger;
            },
            Prompt = _prompt,
            Progress = progress,
            TransientSecrets = transientSecrets.Count > 0 ? transientSecrets : null,
        };

        Directory.CreateDirectory(Path.GetDirectoryName(manifest.ManifestPath)!);
        return ReleaseSessionFactory.ForManifest(manifest.Manifest, manifest.ManifestPath, options);
    }

    private async Task RememberSecretAsync(string value, CancellationToken cancellationToken)
    {
        var store = _session!.SecretStores.FirstOrDefault(s => s.Name is not ("env" or "memory"));
        if (store is null)
        {
            // No persistent keystore on this machine: the value still works for this run, and we say it won't last.
            AppendLogLine(LogLevel.Warning, UiText.NoKeystoreAvailable);
            return;
        }

        await store.SetAsync(SecretKey, value, cancellationToken).ConfigureAwait(true);
        SecretValue = string.Empty;
    }

    public void AppendLogLine(LogLevel level, string text)
    {
        LogLines.Add(new LogLineViewModel(level, text));
        while (LogLines.Count > MaxLogLines)
        {
            LogLines.RemoveAt(0);
        }
    }
}
