using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Pipeline;

public sealed class PreflightRunnerTests : IDisposable
{
    private readonly string _root;

    public PreflightRunnerTests()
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
    public async Task RunAsync_AllTargetsHealthy_CanContinueAndEveryTargetHasAContext()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
        ]);

        var items = new[]
        {
            new PublishPlanItem { Definition = manifest.Targets[0], Target = new FakeTarget("steam") },
            new PublishPlanItem { Definition = manifest.Targets[1], Target = new FakeTarget("sftp") },
        };

        var runner = CreateRunner(manifest);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.True(result.CanContinue);
        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, r => Assert.True(r.Succeeded));
        Assert.Equal(["sftp-drop", "steam-playtest"], result.Contexts.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Fact]
    public async Task RunAsync_OneTargetFailsPreflight_ResultReflectsOnlyThatTargetButRunnerStillReportsAll()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
        ]);

        var items = new[]
        {
            new PublishPlanItem
            {
                Definition = manifest.Targets[0],
                Target = FakeTarget.ThatFailsPreflight("steam", "Steam Guard code required."),
            },
            new PublishPlanItem { Definition = manifest.Targets[1], Target = new FakeTarget("sftp") },
        };

        var runner = CreateRunner(manifest);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.False(result.CanContinue);
        var steamResult = result.Results.Single(r => r.TargetName == "steam-playtest");
        var sftpResult = result.Results.Single(r => r.TargetName == "sftp-drop");
        Assert.Contains("Steam Guard code required.", steamResult.Errors);
        Assert.True(sftpResult.Succeeded);
    }

    [Fact]
    public async Task RunAsync_TwoTargetsFailPreflight_CollectsErrorsFromBothNotJustTheFirst()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
            Target("yandex-disk", "cloud"),
        ]);

        var items = new[]
        {
            new PublishPlanItem
            {
                Definition = manifest.Targets[0],
                Target = FakeTarget.ThatFailsPreflight("steam", "Missing Steam credentials."),
            },
            new PublishPlanItem
            {
                Definition = manifest.Targets[1],
                Target = FakeTarget.ThatFailsPreflight("sftp", "Host unreachable."),
            },
            new PublishPlanItem { Definition = manifest.Targets[2], Target = new FakeTarget("yandex-disk") },
        };

        var runner = CreateRunner(manifest);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.False(result.CanContinue);
        Assert.Contains("Missing Steam credentials.", result.Results.Single(r => r.TargetName == "steam-playtest").Errors);
        Assert.Contains("Host unreachable.", result.Results.Single(r => r.TargetName == "sftp-drop").Errors);
    }

    [Fact]
    public async Task RunAsync_TargetThrowsDuringPreflight_TurnsIntoNamedErrorInsteadOfCrashing()
    {
        var manifest = BuildManifest(targets: [Target("steam", "steam-playtest")]);

        var items = new[]
        {
            new PublishPlanItem
            {
                Definition = manifest.Targets[0],
                Target = FakeTarget.ThatThrowsOnPreflight("steam", new InvalidOperationException("steamcmd not found")),
            },
        };

        var runner = CreateRunner(manifest);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.False(result.CanContinue);
        var steamResult = result.Results.Single();
        Assert.Contains(steamResult.Errors, e => e.Contains("steam-playtest", StringComparison.Ordinal));
        Assert.Contains(steamResult.Errors, e => e.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.Contains(steamResult.Errors, e => e.Contains("steamcmd not found", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_MissingArtifactDirectory_TurnsResolutionFailureIntoNamedPreflightErrorAndSkipsTargetPreflight()
    {
        var manifest = BuildManifest(
            artifacts: new Dictionary<string, ArtifactDefinition>
            {
                ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "missing" },
            },
            targets: [Target("steam", "steam-playtest", artifact: "build")]);

        var target = new FakeTarget("steam");
        var items = new[] { new PublishPlanItem { Definition = manifest.Targets[0], Target = target } };

        var runner = CreateRunner(manifest);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.False(result.CanContinue);
        Assert.Contains(result.Results.Single().Errors, e => e.Contains("build", StringComparison.Ordinal));
        Assert.Empty(target.PreflightCalls); // the artifact never resolved, so the target's own preflight never ran
    }

    [Fact]
    public async Task RunAsync_ArtifactValidatorReportsErrors_BlocksTargetWithoutRunningItsPreflight()
    {
        var buildDir = Path.Combine(_root, "build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "a.bin"), "x");

        var manifest = BuildManifest(
            artifacts: new Dictionary<string, ArtifactDefinition>
            {
                ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            },
            targets: [Target("steam", "steam-playtest", artifact: "build")]);

        var target = new FakeTarget("steam");
        var items = new[] { new PublishPlanItem { Definition = manifest.Targets[0], Target = target } };
        var validator = FakeArtifactValidator.ThatFails("Forbidden file '*.pdb' found in artifact.");

        var runner = new PreflightRunner(CreateResolver(manifest), validator);
        var result = await runner.RunAsync(manifest, items, ContextFactory(manifest), CancellationToken.None);

        Assert.False(result.CanContinue);
        Assert.Contains("Forbidden file '*.pdb' found in artifact.", result.Results.Single().Errors);
        Assert.Empty(target.PreflightCalls);
    }

    private PreflightRunner CreateRunner(ReleaseManifest manifest, string? baseDirectory = null)
        => new(CreateResolver(manifest, baseDirectory), new FakeArtifactValidator());

    private ArtifactResolver CreateResolver(ReleaseManifest manifest, string? baseDirectory = null)
        => new(manifest, baseDirectory ?? _root, _root, new ZipPackager(), new RecordingLogger(), new PassthroughFileNameTemplate());

    private static Func<PublishPlanItem, ResolvedArtifact?, TargetContext> ContextFactory(ReleaseManifest manifest)
        => (item, artifact) => new TargetContext
        {
            Manifest = manifest,
            Definition = item.Definition,
            Artifact = artifact,
            Secrets = new NoOpSecretResolver(),
            Processes = new FakeProcessRunner(),
            Tools = new NoOpToolProvider(),
            Logger = new RecordingLogger(),
            WorkDirectory = Path.GetTempPath(),
            DryRun = false,
            PublishedUrls = new Dictionary<string, string>(),
        };

    private static ReleaseManifest BuildManifest(
        IReadOnlyDictionary<string, ArtifactDefinition>? artifacts = null,
        IReadOnlyList<TargetDefinition>? targets = null) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = artifacts ?? new Dictionary<string, ArtifactDefinition>(),
        Targets = targets ?? [],
    };

    private static TargetDefinition Target(string type, string name, string? artifact = null) => new()
    {
        Type = type,
        Name = name,
        Artifact = artifact,
        Settings = new Dictionary<string, object?>(),
    };

    private sealed class PassthroughFileNameTemplate : IFileNameTemplate
    {
        public string Render(string template) => template;
    }
}
