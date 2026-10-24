using System.Diagnostics;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Interaction;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Pipeline;

/// <summary>
/// Runs a <see cref="PublishPlan"/> end to end: preflight everything first (rule #1 - no upload
/// starts until every target has been checked), then publish sequentially with continue-on-error
/// (rule #2 - there is no rollback, so one failed target must never stop the rest), producing a
/// <see cref="ReleaseReport"/> that shows exactly what shipped and what did not (rule #3).
/// </summary>
public sealed class ReleaseExecutor
{
    private readonly PreflightRunner _preflightRunner;
    private readonly ISecretResolver _secrets;
    private readonly IProcessRunner _processes;
    private readonly IToolProvider _tools;
    private readonly IBuildPortLogger _logger;
    private readonly SecretRedactor _redactor;
    private readonly IUserPrompt _prompt;
    private readonly IReleaseProgress _progress;
    private readonly string _manifestDirectory;

    public ReleaseExecutor(
        PreflightRunner preflightRunner,
        ISecretResolver secrets,
        IProcessRunner processes,
        IToolProvider tools,
        IBuildPortLogger logger,
        SecretRedactor redactor,
        IUserPrompt? prompt = null,
        IReleaseProgress? progress = null,
        string? manifestDirectory = null)
    {
        _manifestDirectory = manifestDirectory ?? Directory.GetCurrentDirectory();
        _prompt = prompt ?? NonInteractivePrompt.Instance;
        _progress = progress ?? NullReleaseProgress.Instance;
        _preflightRunner = preflightRunner;
        _secrets = secrets;
        _processes = processes;
        _tools = tools;
        _logger = logger;
        _redactor = redactor;
    }

    /// <param name="manifest">The release manifest driving this run.</param>
    /// <param name="plan">The targets to run, in order - see <see cref="PublishPlan"/>.</param>
    /// <param name="dryRun">
    /// Flows into every <see cref="TargetContext.DryRun"/>. Preflight still runs for real (it
    /// never mutates remote state per <see cref="ITarget.PreflightAsync"/>'s own contract);
    /// publishing is still invoked so each target can describe what it would do, but the target
    /// itself - not this executor - is responsible for touching nothing remote when the flag is set.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancelling before or during preflight propagates as an ordinary exception: nothing has been
    /// uploaded yet, so there is no partial state worth a report. Cancelling during publishing
    /// (the user's Ctrl+C mid-upload) is different - see the loop below.
    /// </param>
    public async Task<ReleaseReport> ExecuteAsync(
        ReleaseManifest manifest, PublishPlan plan, bool dryRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(plan);

        var startedAt = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        var publishedUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        var workDirectory = CreateWorkDirectory();

        // Defaults to "keep": if something throws out of the try below before we ever reach the
        // end (a bug, or a real OperationCanceledException from preflight), erring on the side of
        // leaving the scratch directory behind for inspection is safer than silently deleting it.
        var keepWorkDirectory = true;
        List<TargetResult> results;
        var blockedByPreflight = false;

        try
        {
            TargetContext BuildContext(PublishPlanItem item, ResolvedArtifact? artifact) => new()
            {
                Manifest = manifest,
                Definition = item.Definition,
                Artifact = artifact,
                Secrets = _secrets,
                Processes = _processes,
                Tools = _tools,
                Logger = _logger,
                WorkDirectory = workDirectory,
                DryRun = dryRun,
                PublishedUrls = publishedUrls,
                Prompt = _prompt,
                ManifestDirectory = _manifestDirectory,
                Progress = _progress,
            };

            var preflight = await _preflightRunner.RunAsync(manifest, plan.Items, BuildContext, cancellationToken)
                .ConfigureAwait(false);

            foreach (var preflightResult in preflight.Results)
            {
                _progress.TargetPreflighted(preflightResult);
            }

            bool wasCancelled;
            if (!preflight.CanContinue)
            {
                var failedTargetNames = string.Join(
                    ", ", preflight.Results.Where(r => !r.Succeeded).Select(r => r.TargetName));

                // Rule #1: one target's preflight error blocks every target's upload, not just its
                // own - so every item in the plan is reported Skipped, including targets whose own
                // preflight found nothing wrong.
                results = plan.Items
                    .Select(item => TargetResult.Skipped(
                        item.Definition.Name,
                        $"Release preflight failed for: {failedTargetNames}. Nothing was published. " +
                        "See the preflight results for details."))
                    .ToList();
                wasCancelled = false;
                blockedByPreflight = true;

                foreach (var skipped in results)
                {
                    _progress.TargetFinished(skipped);
                }
            }
            else
            {
                (results, wasCancelled) = await PublishSequentiallyAsync(
                    plan, preflight.Contexts, publishedUrls, cancellationToken).ConfigureAwait(false);
            }

            keepWorkDirectory = results.Any(r => r.Status == TargetStatus.Failed) || wasCancelled;
        }
        finally
        {
            CleanupWorkDirectory(workDirectory, keepWorkDirectory);
        }

        stopwatch.Stop();
        return ReleaseReport.FromRun(manifest, startedAt, stopwatch.Elapsed, results, _redactor, blockedByPreflight);
    }

    /// <summary>
    /// Publishes every target in order, sequentially - never in parallel, because uploading
    /// gigabytes competes for disk and network bandwidth, and vendor CLIs (steamcmd, bstool,
    /// buildtool) compete for the same local resources (lock files, working directories).
    /// </summary>
    private async Task<(List<TargetResult> Results, bool WasCancelled)> PublishSequentiallyAsync(
        PublishPlan plan,
        IReadOnlyDictionary<string, TargetContext> contexts,
        Dictionary<string, string> publishedUrls,
        CancellationToken cancellationToken)
    {
        var results = new List<TargetResult>(plan.Items.Count);
        var cancelled = false;

        foreach (var item in plan.Items)
        {
            var name = item.Definition.Name;

            if (cancelled)
            {
                var skipped = TargetResult.Skipped(name, "Cancelled: skipped because the release was cancelled before this target started.");
                results.Add(skipped);
                _progress.TargetFinished(skipped);
                continue;
            }

            var context = contexts[name];
            var itemStopwatch = Stopwatch.StartNew();
            _progress.TargetStarted(name);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await item.Target.PublishAsync(context, cancellationToken).ConfigureAwait(false);
                itemStopwatch.Stop();
                result = result with { Duration = itemStopwatch.Elapsed };
                results.Add(result);
                _progress.TargetFinished(result);

                // Later targets (e.g. a server upload that links back to the cloud copy) see this
                // through the very same dictionary reference already captured in their own
                // TargetContext - see the PublishedUrls remark on ExecuteAsync.
                if (result.Status == TargetStatus.Succeeded && result.PublicUrl is { } url)
                {
                    publishedUrls[name] = url;
                }
            }
            catch (OperationCanceledException)
            {
                // Rule: Ctrl+C is not an ordinary target failure. There is no rollback (rule #2),
                // so nothing needs undoing - we simply stop starting new targets and make sure the
                // report can tell this apart from a real failure (the message text, since
                // TargetResult - a contract this file does not own - has no dedicated flag for it).
                itemStopwatch.Stop();
                cancelled = true;
                var cancelledResult = TargetResult.Skipped(name, "Cancelled by the user (Ctrl+C) while this target was publishing.");
                results.Add(cancelledResult);
                _progress.TargetFinished(cancelledResult);
            }
            catch (Exception ex)
            {
                // Continue-on-error (rule #2): a target that throws must not stop the rest of the
                // release - a build already sitting in Steam cannot be unshipped, so the only thing
                // worse than one failed target is a failed target that hides every target after it.
                itemStopwatch.Stop();
                var failed = TargetResult.Failure(name, _redactor.Redact($"{ex.GetType().Name}: {ex.Message}")) with { Duration = itemStopwatch.Elapsed };
                results.Add(failed);
                _progress.TargetFinished(failed);
            }
        }

        return (results, cancelled);
    }

    private static string CreateWorkDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "buildport-run", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private void CleanupWorkDirectory(string workDirectory, bool keep)
    {
        if (keep)
        {
            // A failed or cancelled run may have left partial output in here (a half-written
            // vendor-tool log, a generated VDF script) that is exactly what someone needs to
            // diagnose what happened - deleting it silently would destroy that evidence, so the
            // pipeline leaves it behind and says where.
            _logger.Warning($"Keeping work directory '{workDirectory}' for inspection (a target failed or the run was cancelled).");
            return;
        }

        try
        {
            if (Directory.Exists(workDirectory))
            {
                Directory.Delete(workDirectory, recursive: true);
            }
        }
        catch (IOException ex)
        {
            // Best-effort: a locked file (an antivirus scan, a vendor tool slow to release its
            // handle) must not turn an otherwise-successful release into a crash.
            _logger.Warning($"Could not remove work directory '{workDirectory}': {ex.Message}");
        }
    }
}
