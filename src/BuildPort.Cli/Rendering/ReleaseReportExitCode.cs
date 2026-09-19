using BuildPort.Core.Pipeline;

namespace BuildPort.Cli.Rendering;

/// <summary>
/// Maps a finished <see cref="ReleaseReport"/> onto one of <see cref="ExitCodes"/>. Kept a small
/// pure function so the three-way distinction - full success, partial release, preflight blocked
/// everything - is testable against hand-built reports rather than only through a full run.
/// </summary>
public static class ReleaseReportExitCode
{
    public static int For(ReleaseReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (report.FullySucceeded)
        {
            return ExitCodes.Success;
        }

        if (report.IsPartial)
        {
            return ExitCodes.PartialRelease;
        }

        return report.BlockedByPreflight ? ExitCodes.PreflightFailed : ExitCodes.Error;
    }
}
