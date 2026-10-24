using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets.RtGames;

public sealed class RtGamesTargetTests : IDisposable
{
    private static readonly SecretRef TokenRef = new(SecretRefKind.Environment, "RTGAMES_TOKEN");

    private readonly string _root;
    private readonly string _buildFolder;
    private readonly string _buildToolDirectory;
    private readonly string _buildToolPath;

    public RtGamesTargetTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"buildport-rtgames-test-{Guid.NewGuid():N}");
        _buildFolder = Path.Combine(_root, "build");
        Directory.CreateDirectory(_buildFolder);
        File.WriteAllText(Path.Combine(_buildFolder, "Game.exe"), "stub");

        _buildToolDirectory = Path.Combine(_root, "buildtool");
        Directory.CreateDirectory(_buildToolDirectory);
        _buildToolPath = Path.Combine(_buildToolDirectory, "buildtool.exe");
        File.WriteAllText(_buildToolPath, "stub");
        WriteBuildToolIni("https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task PublishAsync_Success_UsesExactArgumentsAndWorkingDirectory()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "[INFO] Build upload: PASSED");
        var context = CreateContext(runner: runner, secretValue: "abc123token");

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        var invocation = Assert.Single(runner.Invocations);
        Assert.Equal(_buildToolPath, invocation.FileName);
        Assert.Equal(_buildToolDirectory, invocation.WorkingDirectory);

        var expectedArtifactsDir = Path.Combine(_root, ".buildport", "rtgames", "rtgames");
        Assert.Equal(
            new[] { "--src", _buildFolder, "--build", expectedArtifactsDir, "--token", "abc123token", "--locale", "russian", "--log", "verbose" },
            invocation.Arguments);
    }

    [Fact]
    public async Task PublishAsync_PassedAndExitZero_ReturnsSuccess()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "some line", "[INFO] Build upload: PASSED", "trailer");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
    }

    [Fact]
    public async Task PublishAsync_FailedWithExitCodeZero_ReturnsFailure()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "[INFO] Build upload: FAILED");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("FAILED", result.Message);
    }

    [Fact]
    public async Task PublishAsync_NeitherPassedNorFailed_ReturnsUnconfirmedFailure()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "some unrelated diagnostic line");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("unconfirmed", result.Message);
    }

    [Fact]
    public async Task PublishAsync_UpdateLinkWithMatchingHost_ReturnsFailureShowingLink()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Download new version of Buildtool from the link: https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows/buildtool-2.0.zip");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows/buildtool-2.0.zip", result.Message);
    }

    [Fact]
    public async Task PublishAsync_UpdateLinkWithForeignHost_DoesNotRecommendLink()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Download new version of Buildtool from the link: https://evil.example.com/buildtool.zip");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.DoesNotContain("evil.example.com", result.Message);
        Assert.Contains("suspicious", result.Message);
    }

    [Fact]
    public async Task PublishAsync_UpdateLinkOverHttp_DoesNotRecommendLink()
    {
        WriteBuildToolIni("https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows");
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Download new version of Buildtool from the link: http://cdn.igrovoy.rt.ru/buildtool.zip");
        var context = CreateContext(runner: runner);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.DoesNotContain("http://cdn.igrovoy.rt.ru/buildtool.zip", result.Message);
    }

    [Fact]
    public async Task PublishAsync_TokenNeverAppearsInLog()
    {
        const string secretValue = "s3cr3t-rtgames-token";
        var redactor = new SecretRedactor();
        redactor.Register(secretValue);
        var logger = new RecordingLogger(redactor);

        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "[INFO] Build upload: PASSED");
        var context = CreateContext(runner: runner, secretValue: secretValue, logger: logger);

        await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.DoesNotContain(secretValue, logger.AllText);
    }

    [Fact]
    public async Task PreflightAsync_TokenWithSpace_ReturnsError()
    {
        var context = CreateContext(runner: new FakeProcessRunner(), secretValue: "token with space");

        var result = await new RtGamesTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("space or a quote"));
    }

    [Fact]
    public async Task PreflightAsync_ArtifactsDirInsideBuildFolder_ReturnsError()
    {
        var context = CreateContext(
            runner: new FakeProcessRunner(),
            settingsOverrides: new Dictionary<string, object?>
            {
                ["artifacts_dir"] = Path.Combine(_buildFolder, "buildtool-artifacts"),
            });

        var result = await new RtGamesTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("build folder or lives inside it"));
    }

    [Fact]
    public async Task PublishAsync_DryRun_NeverInvokesProcessRunner()
    {
        var runner = new FakeProcessRunner();
        var context = CreateContext(runner: runner, dryRun: true);

        var result = await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task PreflightAsync_ZipArtifact_ReturnsError()
    {
        var zipPath = Path.Combine(_root, "build.zip");
        File.WriteAllText(zipPath, "stub");
        var artifact = new ResolvedArtifact { Name = "zip", Kind = ArtifactKind.Zip, Path = zipPath, SizeBytes = 4 };

        var context = CreateContext(runner: new FakeProcessRunner(), artifact: artifact);

        var result = await new RtGamesTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("Directory artifact"));
    }

    [Fact]
    public async Task PublishAsync_RelativeArtifactsDir_ResolvesAgainstManifestDirectory_NotCurrentDirectory()
    {
        var manifestDirectory = Path.Combine(_root, "manifest-lives-here");
        Directory.CreateDirectory(manifestDirectory);
        Assert.NotEqual(Environment.CurrentDirectory, manifestDirectory);

        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "[INFO] Build upload: PASSED");
        var context = CreateContext(
            runner: runner,
            settingsOverrides: new Dictionary<string, object?> { ["artifacts_dir"] = Path.Combine("rel", "artifacts") },
            manifestDirectory: manifestDirectory);

        await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        var invocation = Assert.Single(runner.Invocations);
        var buildArgumentIndex = Array.IndexOf(invocation.Arguments.ToArray(), "--build");
        var expected = Path.Combine(manifestDirectory, "rel", "artifacts");
        Assert.Equal(expected, invocation.Arguments[buildArgumentIndex + 1]);
    }

    [Fact]
    public async Task PublishAsync_NeverPassesAbortArgument()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "[INFO] Build upload: PASSED");
        var context = CreateContext(runner: runner);

        await new RtGamesTarget().PublishAsync(context, CancellationToken.None);

        var invocation = Assert.Single(runner.Invocations);
        Assert.DoesNotContain("--abort", invocation.Arguments);
    }

    private void WriteBuildToolIni(string updateUrl)
        => File.WriteAllText(Path.Combine(_buildToolDirectory, "buildtool.ini"), $"updateUrl={updateUrl}\n");

    private TargetContext CreateContext(
        FakeProcessRunner runner,
        string secretValue = "abc123token",
        ResolvedArtifact? artifact = null,
        RecordingLogger? logger = null,
        bool dryRun = false,
        Dictionary<string, object?>? settingsOverrides = null,
        string? manifestDirectory = null)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var settings = new Dictionary<string, object?> { ["token"] = "env:RTGAMES_TOKEN" };
        if (settingsOverrides is not null)
        {
            foreach (var (key, value) in settingsOverrides)
            {
                settings[key] = value;
            }
        }

        var definition = new TargetDefinition { Type = "rtgames", Name = "rtgames", Settings = settings };

        var secrets = new FakeSecretResolver();
        secrets.Set(TokenRef, secretValue);

        var resolvedArtifact = artifact ?? new ResolvedArtifact
        {
            Name = "build",
            Kind = ArtifactKind.Directory,
            Path = _buildFolder,
            SizeBytes = 4,
        };

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = resolvedArtifact,
            Secrets = secrets,
            Processes = runner,
            Tools = new StubToolProvider(_buildToolPath),
            Logger = logger ?? new RecordingLogger(),
            WorkDirectory = Path.GetTempPath(),
            DryRun = dryRun,
            PublishedUrls = new Dictionary<string, string>(),
            ManifestDirectory = manifestDirectory ?? _root,
        };
    }

    private sealed class StubToolProvider(string path) : IToolProvider
    {
        public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
            => Task.FromResult(path);

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }
}
