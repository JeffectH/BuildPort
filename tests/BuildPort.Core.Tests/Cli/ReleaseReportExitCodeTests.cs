using BuildPort.Cli;
using BuildPort.Cli.Rendering;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using Xunit;

namespace BuildPort.Core.Tests.Cli;

public sealed class ReleaseReportExitCodeTests
{
    [Fact]
    public void For_EveryTargetSucceeded_ReturnsSuccess()
    {
        var report = BuildReport([TargetResult.Success("a"), TargetResult.Success("b")]);
        Assert.Equal(ExitCodes.Success, ReleaseReportExitCode.For(report));
    }

    [Fact]
    public void For_SomeSucceededSomeFailed_ReturnsPartialRelease()
    {
        var report = BuildReport([TargetResult.Success("a"), TargetResult.Failure("b", "boom")]);
        Assert.Equal(ExitCodes.PartialRelease, ReleaseReportExitCode.For(report));
    }

    [Fact]
    public void For_EveryTargetSkippedByPreflightBlock_ReturnsPreflightFailed_DistinctFromSuccessAndPartial()
    {
        var report = BuildReport(
            [
                TargetResult.Skipped("a", "Release preflight failed for: a. Nothing was published."),
                TargetResult.Skipped("b", "Release preflight failed for: a. Nothing was published."),
            ],
            blockedByPreflight: true);

        var exitCode = ReleaseReportExitCode.For(report);

        Assert.Equal(ExitCodes.PreflightFailed, exitCode);
        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.NotEqual(ExitCodes.PartialRelease, exitCode);
    }

    [Fact]
    public void For_EveryTargetFailedForRealReasons_ReturnsGenericError_NotPreflightFailed()
    {
        var report = BuildReport([TargetResult.Failure("a", "token expired"), TargetResult.Failure("b", "quota exceeded")]);

        var exitCode = ReleaseReportExitCode.For(report);

        Assert.Equal(ExitCodes.Error, exitCode);
        Assert.NotEqual(ExitCodes.PreflightFailed, exitCode);
    }

    [Fact]
    public void For_CancelledBeforeAnyTargetStarted_DoesNotReturnSuccessOrPartial()
    {
        var report = BuildReport(
        [
            TargetResult.Skipped("a", "Cancelled by the user (Ctrl+C) while this target was publishing."),
            TargetResult.Skipped("b", "Cancelled: skipped because the release was cancelled before this target started."),
        ]);

        var exitCode = ReleaseReportExitCode.For(report);

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.NotEqual(ExitCodes.PartialRelease, exitCode);
    }

    private static ReleaseReport BuildReport(
        IReadOnlyList<TargetResult> targets, bool blockedByPreflight = false) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        StartedAt = DateTimeOffset.UtcNow,
        Duration = TimeSpan.FromSeconds(1),
        Targets = targets,
        BlockedByPreflight = blockedByPreflight,
    };
}
