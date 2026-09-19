using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using Xunit;

namespace BuildPort.Core.Tests.Pipeline;

public sealed class RetrySelectorTests : IDisposable
{
    private readonly string _root;

    public RetrySelectorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "BuildPortTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void SelectRetryTargetNames_ReturnsFailedAndSkippedButNeverSucceeded()
    {
        var report = BuildReport(
            TargetResult.Success("cloud"),
            TargetResult.Failure("steam", "Login failed."),
            TargetResult.Skipped("sftp", "Cancelled by the user (Ctrl+C) while this target was publishing."));

        var names = RetrySelector.SelectRetryTargetNames(report);

        Assert.Equal(["steam", "sftp"], names);
        Assert.DoesNotContain("cloud", names);
    }

    [Fact]
    public void SelectRetryTargetNames_AllSucceeded_ReturnsEmpty()
    {
        var report = BuildReport(TargetResult.Success("cloud"), TargetResult.Success("steam"));

        Assert.Empty(RetrySelector.SelectRetryTargetNames(report));
    }

    [Fact]
    public void SelectRetryTargetNamesFromFile_MissingFile_ThrowsFileNotFoundException()
    {
        var path = Path.Combine(_root, "does-not-exist.json");
        Assert.Throws<FileNotFoundException>(() => RetrySelector.SelectRetryTargetNamesFromFile(path));
    }

    [Fact]
    public void SelectRetryTargetNamesFromFile_UnsupportedFormat_ThrowsFormatException()
    {
        var path = Path.Combine(_root, "report.json");
        File.WriteAllText(path, "{ \"not\": \"a release report\" }");

        Assert.Throws<FormatException>(() => RetrySelector.SelectRetryTargetNamesFromFile(path));
    }

    [Fact]
    public async Task SelectRetryTargetNamesFromFile_SavedReport_ReturnsOnlyFailedTargets()
    {
        var report = BuildReport(TargetResult.Success("cloud"), TargetResult.Failure("steam", "Login failed."));
        var path = Path.Combine(_root, "report.json");
        await report.SaveToFileAsync(path, CancellationToken.None);

        var names = RetrySelector.SelectRetryTargetNamesFromFile(path);

        Assert.Equal(["steam"], names);
    }

    private static ReleaseReport BuildReport(params TargetResult[] targets)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        return ReleaseReport.FromRun(manifest, DateTimeOffset.UtcNow, TimeSpan.Zero, targets, new SecretRedactor());
    }
}
