using BuildPort.Cli.Composition;
using BuildPort.Cli.Rendering;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Pipeline;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `publish`: builds the plan, preflights it, and either prints exactly what would happen
/// (<c>--dry-run</c>, which never calls <see cref="Core.Targets.ITarget.PublishAsync"/> - see the
/// dry-run test) or runs the release for real and saves a report <c>--retry-failed</c> can read
/// back later.
/// </summary>
public sealed class PublishCommandHandler
{
    public async Task<int> RunAsync(CliContext context, PublishOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        var logger = context.Logger;

        if (options.RetryFailed && options.Targets is { Count: > 0 })
        {
            logger.Error(
                "--target and --retry-failed cannot be combined. Use --retry-failed alone to re-run " +
                "everything that did not succeed last time, or --target to pick specific targets.");
            return ExitCodes.Error;
        }

        var reportPath = options.ReportPath ?? DefaultReportPath(context.ManifestPath);

        var selectedTargets = options.Targets;
        if (options.RetryFailed)
        {
            IReadOnlyList<string> retryNames;
            try
            {
                retryNames = RetrySelector.SelectRetryTargetNamesFromFile(reportPath);
            }
            catch (Exception ex) when (ex is FileNotFoundException or FormatException)
            {
                logger.Error(ex.Message);
                return ExitCodes.Error;
            }

            if (retryNames.Count == 0)
            {
                logger.Info("Nothing to retry: every target in the last report already succeeded.");
                return ExitCodes.Success;
            }

            logger.Info($"Retrying: {string.Join(", ", retryNames)}.");
            selectedTargets = retryNames;
        }

        PublishPlan plan;
        try
        {
            plan = PublishPlan.Build(context.Manifest, context.Targets, selectedTargets);
        }
        catch (PublishPlanException ex)
        {
            foreach (var planError in ex.Errors)
            {
                logger.Error(planError);
            }

            return ExitCodes.Error;
        }

        if (options.DryRun)
        {
            return await RunDryRunAsync(context, plan, cancellationToken).ConfigureAwait(false);
        }

        ReleaseReport report;
        try
        {
            report = await context.Executor.ExecuteAsync(context.Manifest, plan, dryRun: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancellation before or during preflight propagates as a real exception (nothing was
            // uploaded, so there is no partial report to save) - see PreflightRunner.RunAsync's
            // own cancellationToken remark.
            logger.Error("Cancelled before preflight finished. Nothing was published.");
            return ExitCodes.Error;
        }

        logger.Info(Environment.NewLine + report.ToTable());

        var reportDirectory = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        if (!string.IsNullOrEmpty(reportDirectory))
        {
            Directory.CreateDirectory(reportDirectory);
        }

        await report.SaveToFileAsync(reportPath, CancellationToken.None).ConfigureAwait(false);
        logger.Info($"Report saved to '{reportPath}'.");

        return ReleaseReportExitCode.For(report);
    }

    private static async Task<int> RunDryRunAsync(CliContext context, PublishPlan plan, CancellationToken cancellationToken)
    {
        var logger = context.Logger;

        var previews = await plan.DescribeAsync(context.Artifacts, cancellationToken).ConfigureAwait(false);
        logger.Info(Environment.NewLine + PublishPlan.ToDisplayText(previews));

        var publishedUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        var contextFactory = TargetContextFactory.Create(context, dryRun: true, publishedUrls);

        PreflightRunResult preflightResult;
        try
        {
            preflightResult = await context.Preflight
                .RunAsync(context.Manifest, plan.Items, contextFactory, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            logger.Error("Cancelled.");
            return ExitCodes.Error;
        }

        PreflightPrinter.Print(logger, preflightResult.Results);

        return preflightResult.CanContinue ? ExitCodes.Success : ExitCodes.PreflightFailed;
    }

    /// <summary>
    /// The predictable location `publish` always saves its report to when <c>--report</c> is not
    /// given, and the same place `--retry-failed` reads from by default - the report has to live
    /// somewhere stable, or `--retry-failed` alone would have nothing to find.
    /// </summary>
    public static string DefaultReportPath(string manifestPath)
    {
        var manifestDirectory = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) is { Length: > 0 } dir
            ? dir
            : Directory.GetCurrentDirectory();
        return Path.Combine(manifestDirectory, ".buildport", "last-release-report.json");
    }
}
