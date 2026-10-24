using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Hosting;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Hosting;

public sealed class ReleaseOperationsTests : IDisposable
{
    private readonly string _root;

    public ReleaseOperationsTests()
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
    public async Task PreflightAsync_NeverCallsPublish()
    {
        var manifest = BuildManifest([Target("sftp", "server")]);
        var target = new FakeTarget("sftp");
        var session = CreateSession(manifest, [target]);

        var plan = ReleaseOperations.BuildPlan(session);
        var result = await ReleaseOperations.PreflightAsync(session, plan, CancellationToken.None);

        Assert.True(result.CanContinue);
        Assert.Empty(target.PublishCalls);
        Assert.NotEmpty(target.PreflightCalls);
    }

    [Fact]
    public async Task PreflightAsync_GivesTargetsTheManifestDirectory_NotTheProcessDirectory()
    {
        var manifest = BuildManifest([Target("sftp", "server")]);
        var target = new FakeTarget("sftp");
        var session = CreateSession(manifest, [target]);

        var plan = ReleaseOperations.BuildPlan(session);
        await ReleaseOperations.PreflightAsync(session, plan, CancellationToken.None);

        var context = Assert.Single(target.PreflightCalls);
        Assert.Equal(_root, context.ManifestDirectory);
        Assert.NotEqual(Directory.GetCurrentDirectory(), context.ManifestDirectory);
    }

    [Fact]
    public async Task PublishAsync_RunsPreflightThenPublish()
    {
        var manifest = BuildManifest([Target("sftp", "server")]);
        var target = FakeTarget.ThatSucceedsPublish("sftp");
        var session = CreateSession(manifest, [target]);

        var plan = ReleaseOperations.BuildPlan(session);
        var report = await ReleaseOperations.PublishAsync(session, plan, dryRun: false, CancellationToken.None);

        Assert.True(report.FullySucceeded);
        Assert.NotEmpty(target.PreflightCalls);
        Assert.NotEmpty(target.PublishCalls);
    }

    [Fact]
    public async Task SelectRetryTargetNames_OnlyReturnsTargetsThatDidNotSucceed()
    {
        var manifest = BuildManifest([Target("a", "a"), Target("b", "b")]);
        var a = FakeTarget.ThatSucceedsPublish("a");
        var b = FakeTarget.ThatFailsPublish("b", "boom");
        var session = CreateSession(manifest, [a, b]);

        var plan = ReleaseOperations.BuildPlan(session);
        var report = await ReleaseOperations.PublishAsync(session, plan, dryRun: false, CancellationToken.None);

        var retryNames = ReleaseOperations.SelectRetryTargetNames(report);

        Assert.Equal(["b"], retryNames);
    }

    [Fact]
    public async Task SaveReportAsync_ThenTryLoadLastReport_RoundTrips()
    {
        var manifest = BuildManifest([Target("a", "a")]);
        var a = FakeTarget.ThatSucceedsPublish("a");
        var session = CreateSession(manifest, [a]);

        var plan = ReleaseOperations.BuildPlan(session);
        var report = await ReleaseOperations.PublishAsync(session, plan, dryRun: false, CancellationToken.None);

        await ReleaseOperations.SaveReportAsync(session, report, CancellationToken.None);
        var loaded = ReleaseOperations.TryLoadLastReport(session);

        Assert.NotNull(loaded);
        Assert.Equal(report.Version, loaded!.Version);
    }

    [Fact]
    public void TryLoadLastReport_NoFileYet_ReturnsNull()
    {
        var manifest = BuildManifest([Target("a", "a")]);
        var session = CreateSession(manifest, [new FakeTarget("a")]);

        Assert.Null(ReleaseOperations.TryLoadLastReport(session));
    }

    private ReleaseSession CreateSession(ReleaseManifest manifest, IReadOnlyList<ITarget> targets)
    {
        var logger = new RecordingLogger();
        var redactor = new SecretRedactor();
        var artifactResolver = new ArtifactResolver(
            manifest, _root, _root, new ZipPackager(), logger, new PassthroughFileNameTemplate());
        var preflightRunner = new PreflightRunner(artifactResolver, new FakeArtifactValidator());
        var executor = new ReleaseExecutor(
            preflightRunner,
            new NoOpSecretResolver(),
            new FakeProcessRunner(),
            new NoOpToolProvider(),
            logger,
            redactor);

        var manifestPath = Path.Combine(_root, "release.yaml");
        File.WriteAllText(manifestPath, "version: \"1.0.0\"\n");

        return new ReleaseSession
        {
            Manifest = manifest,
            ManifestPath = manifestPath,
            ManifestDirectory = _root,
            Logger = logger,
            Redactor = redactor,
            SecretStores = [],
            Secrets = new NoOpSecretResolver(),
            Processes = new FakeProcessRunner(),
            Tools = new NoOpToolProvider(),
            Artifacts = artifactResolver,
            Preflight = preflightRunner,
            Executor = executor,
            Targets = targets,
            WorkDirectory = _root,
            ReportPath = Path.Combine(_root, ".buildport", "last-release-report.json"),
        };
    }

    private static ReleaseManifest BuildManifest(IReadOnlyList<TargetDefinition> targets) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = new Dictionary<string, ArtifactDefinition>(),
        Targets = targets,
    };

    private static TargetDefinition Target(string type, string name) => new()
    {
        Type = type,
        Name = name,
        Artifact = null,
        Settings = new Dictionary<string, object?>(),
    };

    private sealed class PassthroughFileNameTemplate : IFileNameTemplate
    {
        public string Render(string template) => template;
    }
}
