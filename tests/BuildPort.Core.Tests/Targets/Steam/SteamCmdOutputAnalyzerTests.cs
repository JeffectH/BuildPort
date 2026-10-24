using BuildPort.Core.Targets.Steam;
using Xunit;

namespace BuildPort.Core.Tests.Targets.Steam;

public sealed class SteamCmdOutputAnalyzerTests
{
    [Fact]
    public void Analyze_ExitZeroWithBuildId_Succeeds()
    {
        var outcome = SteamCmdOutputAnalyzer.Analyze(0,
        [
            "Logging in user 'testuser' to Steam Public...OK",
            "Building depot 481...",
            "Successfully finished AppID 480 build (BuildID 1234567).",
        ]);

        Assert.True(outcome.Succeeded);
        Assert.Equal("1234567", outcome.BuildId);
    }

    [Fact]
    public void Analyze_ExitNonZero_Fails()
    {
        var outcome = SteamCmdOutputAnalyzer.Analyze(5, ["Logging in user 'testuser' to Steam Public...OK"]);

        Assert.False(outcome.Succeeded);
    }

    [Fact]
    public void Analyze_ExitZeroButErrorLinePresent_Fails()
    {
        var outcome = SteamCmdOutputAnalyzer.Analyze(0,
        [
            "Starting AppID 480 build (flags 0x0).",
            "Building depot 481...",
            "ERROR! Failed to commit build for AppID 480 : Failure",
        ]);

        Assert.False(outcome.Succeeded);
        Assert.Contains("Failed to commit build for AppID 480", outcome.ErrorDetail);
    }

    [Fact]
    public void TryParseProgressPercent_ConfirmedSteamCmdFormat_ParsesPercent()
    {
        var parsed = SteamCmdOutputAnalyzer.TryParseProgressPercent(" 10083.6MB (61%)", out var percent);

        Assert.True(parsed);
        Assert.Equal(61, percent);
    }

    [Fact]
    public void TryParseProgressPercent_UnrelatedLine_ReturnsFalse()
    {
        var parsed = SteamCmdOutputAnalyzer.TryParseProgressPercent("Logging in user 'testuser'", out _);

        Assert.False(parsed);
    }
}
