using BuildPort.Core.Artifacts;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;

namespace BuildPort.Core.Hosting;

public static class ReleaseOperations
{
    public static PublishPlan BuildPlan(ReleaseSession session, IReadOnlyCollection<string>? selectedTargetNames = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        return PublishPlan.Build(session.Manifest, session.Targets, selectedTargetNames);
    }

    public static Task<PreflightRunResult> PreflightAsync(
        ReleaseSession session, PublishPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plan);

        var publishedUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        Func<PublishPlanItem, ResolvedArtifact?, TargetContext> contextFactory = (item, artifact) => new TargetContext
        {
            Manifest = session.Manifest,
            Definition = item.Definition,
            Artifact = artifact,
            Secrets = session.Secrets,
            Processes = session.Processes,
            Tools = session.Tools,
            Logger = session.Logger,
            WorkDirectory = session.WorkDirectory,
            DryRun = false,
            PublishedUrls = publishedUrls,
            ManifestDirectory = session.ManifestDirectory,
        };

        return session.Preflight.RunAsync(session.Manifest, plan.Items, contextFactory, cancellationToken);
    }

    public static Task<ReleaseReport> PublishAsync(
        ReleaseSession session, PublishPlan plan, bool dryRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plan);
        return session.Executor.ExecuteAsync(session.Manifest, plan, dryRun, cancellationToken);
    }

    public static IReadOnlyList<string> SelectRetryTargetNames(ReleaseReport report)
        => RetrySelector.SelectRetryTargetNames(report);

    public static Task SaveReportAsync(ReleaseSession session, ReleaseReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(report);

        var directory = Path.GetDirectoryName(session.ReportPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return report.SaveToFileAsync(session.ReportPath, cancellationToken);
    }

    public static ReleaseReport? TryLoadLastReport(ReleaseSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!File.Exists(session.ReportPath))
        {
            return null;
        }

        try
        {
            return ReleaseReport.LoadFromFile(session.ReportPath);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
