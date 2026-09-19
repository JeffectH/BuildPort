using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Pipeline;

public sealed class ReleaseExecutorTests : IDisposable
{
    private readonly string _root;

    public ReleaseExecutorTests()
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
    public async Task ExecuteAsync_PreflightFailsForOneTarget_NoTargetIsPublishedAndAllAreSkipped()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
            Target("yandex-disk", "cloud"),
        ]);

        var steam = FakeTarget.ThatFailsPreflight("steam", "Missing Steam credentials.");
        var sftp = new FakeTarget("sftp");
        var yandex = new FakeTarget("yandex-disk");

        var plan = PublishPlan.Build(manifest, [steam, sftp, yandex]);
        var executor = CreateExecutor(manifest);

        var report = await executor.ExecuteAsync(manifest, plan, dryRun: false, CancellationToken.None);

        Assert.All(report.Targets, t => Assert.Equal(TargetStatus.Skipped, t.Status));
        Assert.Empty(sftp.PublishCalls);
        Assert.Empty(yandex.PublishCalls);
        Assert.Empty(steam.PublishCalls);
        Assert.False(report.FullySucceeded);
        Assert.False(report.IsPartial); // nothing succeeded, so this is a clean stop, not a partial release
    }

    [Fact]
    public async Task ExecuteAsync_TwoOfFiveTargetsFail_RemainingThreeStillRunAndReportShowsPartialRelease()
    {
        var manifest = BuildManifest(targets:
        [
            Target("a", "a"),
            Target("b", "b"),
            Target("c", "c"),
            Target("d", "d"),
            Target("e", "e"),
        ]);

        var targets = new ITarget[]
        {
            FakeTarget.ThatSucceedsPublish("a"),
            FakeTarget.ThatFailsPublish("b", "Upload rejected: quota exceeded."),
            FakeTarget.ThatSucceedsPublish("c"),
            FakeTarget.ThatThrowsOnPublish("d", new InvalidOperationException("token expired")),
            FakeTarget.ThatSucceedsPublish("e"),
        };

        var plan = PublishPlan.Build(manifest, targets);
        var executor = CreateExecutor(manifest);

        var report = await executor.ExecuteAsync(manifest, plan, dryRun: false, CancellationToken.None);

        Assert.Equal(5, report.Targets.Count);
        Assert.Equal(3, report.Targets.Count(t => t.Status == TargetStatus.Succeeded));
        Assert.Equal(2, report.Targets.Count(t => t.Status == TargetStatus.Failed));
        Assert.True(report.IsPartial);
        Assert.False(report.FullySucceeded);

        var dResult = report.Targets.Single(t => t.TargetName == "d");
        Assert.Contains("InvalidOperationException", dResult.Message);
        Assert.Contains("token expired", dResult.Message);
    }

    [Fact]
    public async Task ExecuteAsync_CancelledMidRun_RemainingTargetsAreSkippedAndDistinguishableFromFailure()
    {
        var manifest = BuildManifest(targets:
        [
            Target("a", "a"),
            Target("b", "b"),
            Target("c", "c"),
        ]);

        using var cts = new CancellationTokenSource();

        var a = FakeTarget.ThatSucceedsPublish("a");
        var b = new FakeTarget("b");
        b.OnPublish = (_, _) =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };
        var c = new FakeTarget("c");

        var plan = PublishPlan.Build(manifest, [a, b, c]);
        var executor = CreateExecutor(manifest);

        var report = await executor.ExecuteAsync(manifest, plan, dryRun: false, cts.Token);

        Assert.Equal(TargetStatus.Succeeded, report.Targets.Single(t => t.TargetName == "a").Status);

        var bResult = report.Targets.Single(t => t.TargetName == "b");
        Assert.Equal(TargetStatus.Skipped, bResult.Status);
        Assert.Contains("Cancelled", bResult.Message);

        var cResult = report.Targets.Single(t => t.TargetName == "c");
        Assert.Equal(TargetStatus.Skipped, cResult.Status);
        Assert.Contains("Cancelled", cResult.Message);
        Assert.Empty(c.PublishCalls); // never started

        // Distinguishable from an ordinary failure: no Failed status anywhere in this report.
        Assert.DoesNotContain(report.Targets, t => t.Status == TargetStatus.Failed);
    }

    [Fact]
    public async Task ExecuteAsync_EarlierTargetPublicUrl_IsVisibleToLaterTargetThroughContext()
    {
        var manifest = BuildManifest(targets:
        [
            Target("yandex-disk", "cloud"),
            Target("sftp", "server"),
        ]);

        var cloud = FakeTarget.ThatSucceedsPublish("yandex-disk", publicUrl: "https://disk.yandex.ru/abc123");
        string? seenUrl = null;
        var server = new FakeTarget("sftp");
        server.OnPublish = (context, _) =>
        {
            context.PublishedUrls.TryGetValue("cloud", out seenUrl);
            return Task.FromResult(TargetResult.Success("server"));
        };

        var plan = PublishPlan.Build(manifest, [cloud, server]);
        var executor = CreateExecutor(manifest);

        await executor.ExecuteAsync(manifest, plan, dryRun: false, CancellationToken.None);

        Assert.Equal("https://disk.yandex.ru/abc123", seenUrl);
    }

    [Fact]
    public async Task ExecuteAsync_SecretInTargetMessage_IsRedactedInTheReport()
    {
        var manifest = BuildManifest(targets: [Target("sftp", "server")]);
        const string secret = "super-secret-token-value";

        var redactor = new SecretRedactor();
        redactor.Register(secret);

        var failing = FakeTarget.ThatFailsPublish("sftp", $"Authentication failed with token {secret}.");
        var plan = PublishPlan.Build(manifest, [failing]);
        var executor = CreateExecutor(manifest, redactor);

        var report = await executor.ExecuteAsync(manifest, plan, dryRun: false, CancellationToken.None);
        var json = report.ToJson();

        Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Placeholder, report.Targets.Single().Message!);
    }

    private ReleaseExecutor CreateExecutor(ReleaseManifest manifest, SecretRedactor? redactor = null)
    {
        var resolver = new ArtifactResolver(
            manifest, _root, _root, new ZipPackager(), new RecordingLogger(), new PassthroughFileNameTemplate());
        var preflightRunner = new PreflightRunner(resolver, new FakeArtifactValidator());

        return new ReleaseExecutor(
            preflightRunner,
            new NoOpSecretResolver(),
            new FakeProcessRunner(),
            new NoOpToolProvider(),
            new RecordingLogger(),
            redactor ?? new SecretRedactor());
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
