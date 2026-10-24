using BuildPort.Core.Targets;
using BuildPort.Gui.ViewModels;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class UploadRunViewModelTests
{
    private static UploadRunViewModel CreateViewModel()
        => new("Server", _ => Task.CompletedTask, _ => { });

    [Fact]
    public void ApplyPreflight_Succeeded_SetsReadyStatus()
    {
        var target = CreateViewModel();

        target.ApplyPreflight(PreflightResult.Ok("server", "details"));

        Assert.Equal(TargetStatusDisplay.Ready, target.Status);
    }

    [Fact]
    public void ApplyPreflight_Failed_SetsPreflightFailedStatusWithMessage()
    {
        var target = CreateViewModel();

        target.ApplyPreflight(PreflightResult.Failed("server", "missing credentials"));

        Assert.Equal(TargetStatusDisplay.PreflightFailed, target.Status);
        Assert.Contains("missing credentials", target.Message);
    }

    [Fact]
    public void ApplyStarted_SetsUploadingStatus()
    {
        var target = CreateViewModel();

        target.ApplyStarted();

        Assert.Equal(TargetStatusDisplay.Uploading, target.Status);
    }

    [Fact]
    public void ApplyFinished_Succeeded_SetsSucceededStatusAndPublicUrl()
    {
        var target = CreateViewModel();

        target.ApplyFinished(TargetResult.Success("server", publicUrl: "https://example.com/build.zip"));

        Assert.Equal(TargetStatusDisplay.Succeeded, target.Status);
        Assert.Equal("https://example.com/build.zip", target.PublicUrl);
        Assert.True(target.HasPublicUrl);
    }

    [Fact]
    public void ApplyFinished_Failed_SetsFailedStatusWithMessage()
    {
        var target = CreateViewModel();

        target.ApplyFinished(TargetResult.Failure("server", "upload rejected"));

        Assert.Equal(TargetStatusDisplay.Failed, target.Status);
        Assert.Equal("upload rejected", target.Message);
    }

    [Fact]
    public void ApplyFinished_Skipped_SetsSkippedStatus()
    {
        var target = CreateViewModel();

        target.ApplyFinished(TargetResult.Skipped("server", "blocked by preflight"));

        Assert.Equal(TargetStatusDisplay.Skipped, target.Status);
    }

    [Fact]
    public void ResetForRun_ClearsPreviousRunState()
    {
        var target = CreateViewModel();
        target.ApplyFinished(TargetResult.Success("server", "done", "https://example.com"));

        target.ResetForRun();

        Assert.Equal(TargetStatusDisplay.Waiting, target.Status);
        Assert.Null(target.PublicUrl);
        Assert.Equal(string.Empty, target.Message);
        Assert.Null(target.ProgressFraction);
    }
}
