using BuildPort.Cli;
using BuildPort.Cli.Cli;
using BuildPort.Cli.Commands;
using BuildPort.Core.Manifest;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Cli.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Cli;

public sealed class PublishCommandHandlerTests : IDisposable
{
    private readonly string _root;

    public PublishCommandHandlerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "BuildPortCliTests", Guid.NewGuid().ToString("N"));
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
    public async Task RunAsync_AllTargetsSucceed_ReturnsSuccessExitCodeAndSavesReport()
    {
        var manifest = BuildManifest([Target("a"), Target("b")]);
        var targets = new ITarget[] { FakeTarget.ThatSucceedsPublish("a"), FakeTarget.ThatSucceedsPublish("b") };
        var context = CliContextTestFactory.Create(manifest, _root, targets);
        var reportPath = Path.Combine(_root, "report.json");

        var exitCode = await new PublishCommandHandler().RunAsync(
            context, new PublishOptions { DryRun = false, RetryFailed = false, ReportPath = reportPath }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.True(File.Exists(reportPath));
    }

    [Fact]
    public async Task RunAsync_OneTargetFails_ReturnsPartialReleaseExitCode()
    {
        var manifest = BuildManifest([Target("a"), Target("b")]);
        var targets = new ITarget[] { FakeTarget.ThatSucceedsPublish("a"), FakeTarget.ThatFailsPublish("b", "boom") };
        var context = CliContextTestFactory.Create(manifest, _root, targets);

        var exitCode = await new PublishCommandHandler().RunAsync(
            context,
            new PublishOptions { DryRun = false, RetryFailed = false, ReportPath = Path.Combine(_root, "report.json") },
            CancellationToken.None);

        Assert.Equal(ExitCodes.PartialRelease, exitCode);
    }

    [Fact]
    public async Task RunAsync_PreflightFails_ReturnsExitCodeDistinctFromSuccessAndPartial()
    {
        var manifest = BuildManifest([Target("a")]);
        var targets = new ITarget[] { FakeTarget.ThatFailsPreflight("a", "no credentials configured") };
        var context = CliContextTestFactory.Create(manifest, _root, targets);

        var exitCode = await new PublishCommandHandler().RunAsync(
            context,
            new PublishOptions { DryRun = false, RetryFailed = false, ReportPath = Path.Combine(_root, "report.json") },
            CancellationToken.None);

        Assert.Equal(ExitCodes.PreflightFailed, exitCode);
        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.NotEqual(ExitCodes.PartialRelease, exitCode);
    }

    [Fact]
    public async Task RunAsync_DryRun_NeverCallsPublishOnAnyTarget_ButStillRunsPreflight()
    {
        var manifest = BuildManifest([Target("a"), Target("b")]);
        var a = new FakeTarget("a");
        var b = new FakeTarget("b");
        var context = CliContextTestFactory.Create(manifest, _root, [a, b]);

        var exitCode = await new PublishCommandHandler().RunAsync(
            context, new PublishOptions { DryRun = true, RetryFailed = false }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(a.PublishCalls);
        Assert.Empty(b.PublishCalls);
        Assert.NotEmpty(a.PreflightCalls);
        Assert.NotEmpty(b.PreflightCalls);
    }

    [Fact]
    public async Task RunAsync_TargetOptionRepeated_OnlyRunsSelectedTargets()
    {
        var manifest = BuildManifest([Target("a"), Target("b"), Target("c")]);
        var a = FakeTarget.ThatSucceedsPublish("a");
        var b = FakeTarget.ThatSucceedsPublish("b");
        var c = FakeTarget.ThatSucceedsPublish("c");
        var context = CliContextTestFactory.Create(manifest, _root, [a, b, c]);

        var options = new PublishOptions
        {
            DryRun = false,
            RetryFailed = false,
            Targets = ["a", "c"],
            ReportPath = Path.Combine(_root, "report.json"),
        };

        var exitCode = await new PublishCommandHandler().RunAsync(context, options, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotEmpty(a.PublishCalls);
        Assert.Empty(b.PublishCalls);
        Assert.NotEmpty(c.PublishCalls);
    }

    [Fact]
    public async Task RunAsync_RetryFailedWithTargetOption_IsRejectedAsAmbiguous()
    {
        var manifest = BuildManifest([Target("a")]);
        var context = CliContextTestFactory.Create(manifest, _root, [new FakeTarget("a")]);

        var options = new PublishOptions { DryRun = false, RetryFailed = true, Targets = ["a"] };
        var exitCode = await new PublishCommandHandler().RunAsync(context, options, CancellationToken.None);

        Assert.Equal(ExitCodes.Error, exitCode);
    }

    [Fact]
    public async Task RunAsync_RetryFailedWithNoSavedReport_ReturnsErrorWithoutThrowing()
    {
        var manifest = BuildManifest([Target("a")]);
        var context = CliContextTestFactory.Create(manifest, _root, [new FakeTarget("a")]);

        var options = new PublishOptions
        {
            DryRun = false,
            RetryFailed = true,
            ReportPath = Path.Combine(_root, "does-not-exist.json"),
        };

        var exitCode = await new PublishCommandHandler().RunAsync(context, options, CancellationToken.None);

        Assert.Equal(ExitCodes.Error, exitCode);
    }

    [Fact]
    public async Task CommandRunner_MissingManifestFile_ReturnsErrorWithoutThrowing()
    {
        var exitCode = await CommandRunner.RunWithManifestAsync(
            Path.Combine(_root, "does-not-exist.yaml"),
            verbose: false,
            noColor: true,
            (_, _) => Task.FromResult(ExitCodes.Success),
            CancellationToken.None);

        Assert.Equal(ExitCodes.Error, exitCode);
    }

    private static ReleaseManifest BuildManifest(IReadOnlyList<TargetDefinition> targets) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = new Dictionary<string, ArtifactDefinition>(),
        Targets = targets,
    };

    private static TargetDefinition Target(string name) => new()
    {
        Type = name,
        Name = name,
        Artifact = null,
        Settings = new Dictionary<string, object?>(),
    };
}
