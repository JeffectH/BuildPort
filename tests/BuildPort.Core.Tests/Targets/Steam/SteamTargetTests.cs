using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Targets.Steam;

public sealed class SteamTargetTests : IDisposable
{
    private readonly List<string> _tempDirectories = [];

    [Fact]
    public async Task PublishAsync_SuccessfulRun_ReturnsSucceededWithBuildId()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(
            0,
            "Logging in user 'testuser' to Steam Public...OK",
            "Building depot 481...",
            "Successfully finished AppID 480 build (BuildID 1234567).");

        var context = CreateContext(runner, artifactPath: CreateArtifactFolder());

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Contains("1234567", result.Message);
    }

    [Fact]
    public async Task PublishAsync_ExitZeroButErrorLine_ReturnsFailure()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Starting AppID 480 build (flags 0x0).", "ERROR! Failed to commit build for AppID 480 : Failure");

        var context = CreateContext(runner, artifactPath: CreateArtifactFolder());

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("Failed to commit build for AppID 480", result.Message);
    }

    [Fact]
    public async Task PublishAsync_SteamGuardInteractive_CodeIsSentToStdinAndRequestedOnce()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(
            0,
            "Logging in user 'testuser' to Steam Public...",
            "This computer has not been authenticated. Enter the Steam Guard code sent to your email.",
            "Successfully finished AppID 480 build (BuildID 42).");

        var prompt = new FakeUserPrompt { IsInteractive = true, CodeToReturn = "ABC12" };
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), prompt: prompt);

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Equal(1, prompt.RequestCount);
        Assert.Contains("ABC12", runner.StandardInputWrites);
    }

    [Fact]
    public async Task PublishAsync_SteamGuardNonInteractive_FailsAndSendsNothingToStdin()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(
            1,
            "Logging in user 'testuser' to Steam Public...",
            "This computer has not been authenticated. Enter the Steam Guard code sent to your email.");

        var prompt = new FakeUserPrompt { IsInteractive = false };
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), prompt: prompt);

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("non-interactively", result.Message);
        Assert.Empty(runner.StandardInputWrites);
    }

    [Fact]
    public async Task PublishAsync_PasswordConfigured_NeverAppearsInArgumentsOrLog()
    {
        var secretRef = new SecretRef(SecretRefKind.Keystore, "steam/password");
        var secrets = new FakeSecretResolver();
        secrets.Set(secretRef, "s3cr3t-steam-password");

        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Successfully finished AppID 480 build (BuildID 42).");

        var logger = new RecordingLogger();
        var context = CreateContext(
            runner,
            artifactPath: CreateArtifactFolder(),
            secrets: secrets,
            logger: logger,
            passwordRef: "keystore:steam/password");

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        var invocation = Assert.Single(runner.Invocations);
        Assert.DoesNotContain(invocation.Arguments, arg => arg.Contains("s3cr3t-steam-password"));
        Assert.DoesNotContain("s3cr3t-steam-password", logger.AllText);
    }

    [Fact]
    public async Task PublishAsync_DryRun_NeverInvokesProcessRunner()
    {
        var runner = new FakeProcessRunner();
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), dryRun: true);

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task PreflightAsync_ZipArtifact_ReturnsError()
    {
        var runner = new FakeProcessRunner();
        var context = CreateContext(runner, artifact: new ResolvedArtifact
        {
            Name = "windows_zip",
            Kind = ArtifactKind.Zip,
            Path = "C:/fake/build.zip",
            SizeBytes = 42,
        });

        var result = await new SteamTarget(new FakeSteamStaleProcessTerminator()).PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("FOLDER"));
    }

    [Fact]
    public async Task PublishAsync_TempVdfIsDeletedAfterSuccessfulRun()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Successfully finished AppID 480 build (BuildID 42).");

        var workDirectory = CreateArtifactFolder();
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), workDirectory: workDirectory);

        await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Empty(Directory.GetFiles(workDirectory, "buildport-steam-*.vdf"));
    }

    [Fact]
    public async Task PublishAsync_TempVdfIsDeletedAfterFailedRun()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "ERROR! Failed to commit build for AppID 480 : Failure");

        var workDirectory = CreateArtifactFolder();
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), workDirectory: workDirectory);

        await new SteamTarget(new FakeSteamStaleProcessTerminator()).PublishAsync(context, CancellationToken.None);

        Assert.Empty(Directory.GetFiles(workDirectory, "buildport-steam-*.vdf"));
    }

    [Fact]
    public async Task PublishAsync_StaleProcessTerminator_CalledWithResolvedSteamCmdPath()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "Successfully finished AppID 480 build (BuildID 42).");

        var toolProvider = new FakeSteamToolProvider();
        var terminator = new FakeSteamStaleProcessTerminator();
        var context = CreateContext(runner, artifactPath: CreateArtifactFolder(), toolProvider: toolProvider);

        await new SteamTarget(terminator).PublishAsync(context, CancellationToken.None);

        var requestedPath = Assert.Single(terminator.RequestedPaths);
        Assert.Equal(toolProvider.Path, requestedPath);
    }

    private TargetContext CreateContext(
        FakeProcessRunner runner,
        string? artifactPath = null,
        ResolvedArtifact? artifact = null,
        FakeSecretResolver? secrets = null,
        RecordingLogger? logger = null,
        FakeUserPrompt? prompt = null,
        RecordingReleaseProgress? progress = null,
        FakeSteamToolProvider? toolProvider = null,
        string? passwordRef = null,
        bool dryRun = false,
        string? workDirectory = null)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var resolvedArtifact = artifact ?? new ResolvedArtifact
        {
            Name = "windows_build",
            Kind = ArtifactKind.Directory,
            Path = artifactPath ?? CreateArtifactFolder(),
            SizeBytes = 1024,
        };

        var credentials = new Dictionary<string, object?> { ["username"] = "testuser" };
        if (passwordRef is not null)
        {
            credentials["password"] = passwordRef;
        }

        var settings = new Dictionary<string, object?>
        {
            ["app_id"] = "480",
            ["depot_id"] = "481",
            ["branch"] = "playtest",
            ["credentials"] = credentials,
        };

        var definition = new TargetDefinition { Type = "steam", Name = "steam-playtest", Settings = settings };
        var work = workDirectory ?? CreateArtifactFolder();

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = resolvedArtifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = runner,
            Tools = toolProvider ?? new FakeSteamToolProvider(),
            Logger = logger ?? new RecordingLogger(),
            WorkDirectory = work,
            DryRun = dryRun,
            PublishedUrls = new Dictionary<string, string>(),
            Prompt = prompt ?? new FakeUserPrompt(),
            Progress = progress ?? new RecordingReleaseProgress(),
        };
    }

    private string CreateArtifactFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "buildport-steam-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "game.exe"), "fake-binary");
        _tempDirectories.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (var directory in _tempDirectories)
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
