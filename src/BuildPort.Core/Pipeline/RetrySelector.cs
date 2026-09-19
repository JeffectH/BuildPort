using BuildPort.Core.Targets;

namespace BuildPort.Core.Pipeline;

/// <summary>
/// Reads back a saved <see cref="ReleaseReport"/> to answer "what does <c>--retry-failed</c> need
/// to run again". A target that already succeeded is never a candidate - rule #2 (no rollback)
/// means retrying it would be redundant at best and a conflicting second upload at worst.
/// </summary>
public static class RetrySelector
{
    /// <summary>
    /// Names of every target that did not succeed: failed outright, or skipped - whether because
    /// an earlier preflight failure blocked the whole release, or because the run was cancelled
    /// partway through. Either way there is nothing to protect by leaving it out of a retry.
    /// </summary>
    public static IReadOnlyList<string> SelectRetryTargetNames(ReleaseReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return [.. report.Targets
            .Where(t => t.Status != TargetStatus.Succeeded)
            .Select(t => t.TargetName)];
    }

    /// <summary>
    /// Loads the report at <paramref name="reportPath"/> and returns
    /// <see cref="SelectRetryTargetNames"/> for it.
    /// </summary>
    public static IReadOnlyList<string> SelectRetryTargetNamesFromFile(string reportPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);

        if (!File.Exists(reportPath))
        {
            throw new FileNotFoundException(
                $"Release report not found at '{reportPath}'. Run a release first, or check the " +
                "path passed to --retry-failed.",
                reportPath);
        }

        ReleaseReport report;
        try
        {
            report = ReleaseReport.FromJson(File.ReadAllText(reportPath));
        }
        catch (FormatException ex)
        {
            throw new FormatException(
                $"'{reportPath}' is not a release report --retry-failed can read: {ex.Message}", ex);
        }

        return SelectRetryTargetNames(report);
    }
}
