using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets;

public sealed class SftpTargetTests : IDisposable
{
    private readonly string _artifactPath;

    public SftpTargetTests()
    {
        _artifactPath = Path.Combine(Path.GetTempPath(), $"buildport-sftp-test-{Guid.NewGuid():N}.zip");
        File.WriteAllText(_artifactPath, new string('x', 128));
    }

    public void Dispose()
    {
        if (File.Exists(_artifactPath))
        {
            File.Delete(_artifactPath);
        }
    }

    [Fact]
    public async Task PreflightAsync_BothRemotePathAndRemoteDirConfigured_ReturnsError()
    {
        var context = CreateContext(new()
        {
            ["host"] = "build-drop.example.com",
            ["username"] = "deploy",
            ["password"] = "env:BUILDPORT_TEST_PASSWORD",
            ["remote_path"] = "/releases/game.zip",
            ["remote_dir"] = "/releases",
        });

        var result = await new SftpTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("remote_path") && e.Contains("remote_dir"));
    }

    [Fact]
    public async Task PreflightAsync_NeitherRemotePathNorRemoteDirConfigured_ReturnsError()
    {
        var context = CreateContext(new()
        {
            ["host"] = "build-drop.example.com",
            ["username"] = "deploy",
            ["password"] = "env:BUILDPORT_TEST_PASSWORD",
        });

        var result = await new SftpTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("remote_path") && e.Contains("remote_dir"));
    }

    [Fact]
    public async Task PreflightAsync_NeitherPrivateKeyNorPasswordConfigured_ReturnsError()
    {
        var context = CreateContext(new()
        {
            ["host"] = "build-drop.example.com",
            ["username"] = "deploy",
            ["remote_dir"] = "/releases",
        });

        var result = await new SftpTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("private_key") && e.Contains("password"));
    }

    [Fact]
    public async Task PreflightAsync_BothPrivateKeyAndPasswordConfigured_ReturnsError()
    {
        var context = CreateContext(new()
        {
            ["host"] = "build-drop.example.com",
            ["username"] = "deploy",
            ["password"] = "env:BUILDPORT_TEST_PASSWORD",
            ["private_key"] = "env:BUILDPORT_TEST_KEY",
            ["remote_dir"] = "/releases",
        });

        var result = await new SftpTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("private_key") && e.Contains("password"));
    }

    [Fact]
    public async Task PreflightAsync_PasswordSecretNotConfigured_ReturnsErrorNotException()
    {
        var context = CreateContext(new()
        {
            ["host"] = "build-drop.example.com",
            ["username"] = "deploy",
            ["password"] = "env:BUILDPORT_TEST_PASSWORD_MISSING",
            ["remote_dir"] = "/releases",
        });

        var result = await new SftpTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("BUILDPORT_TEST_PASSWORD_MISSING"));
    }

    [Fact]
    public async Task PublishAsync_DryRun_DoesNotConnectAndReturnsPlanInLog()
    {
        var logger = new RecordingLogger();
        var context = CreateContext(
            new()
            {
                ["host"] = "build-drop.example.com",
                ["username"] = "deploy",
                ["password"] = "env:BUILDPORT_TEST_PASSWORD",
                ["remote_dir"] = "/releases/{game}",
            },
            logger: logger,
            dryRun: true);

        var result = await new SftpTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);

        var fileName = Path.GetFileName(_artifactPath);
        Assert.Contains(logger.Messages, m => m.Contains("dry run") && m.Contains($"/releases/TestGame/{fileName}"));
        Assert.Contains(logger.Messages, m => m.Contains($"/releases/TestGame/.{fileName}.buildport-tmp-"));
    }

    [Fact]
    public async Task PublishAsync_DryRun_RemotePathUsedVerbatimWhenConfigured()
    {
        var logger = new RecordingLogger();
        var context = CreateContext(
            new()
            {
                ["host"] = "build-drop.example.com",
                ["username"] = "deploy",
                ["password"] = "env:BUILDPORT_TEST_PASSWORD",
                ["remote_path"] = "/srv/www/game_{version}.zip",
            },
            logger: logger,
            dryRun: true);

        var result = await new SftpTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Contains(logger.Messages, m => m.Contains("/srv/www/game_1.2.3.zip"));
    }

    private TargetContext CreateContext(
        Dictionary<string, object?> settings,
        RecordingLogger? logger = null,
        bool dryRun = false,
        FakeSecretResolver? secrets = null)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.2.3",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var definition = new TargetDefinition { Type = "sftp", Name = "sftp-target", Settings = settings };

        var artifact = new ResolvedArtifact
        {
            Name = "release-zip",
            Kind = ArtifactKind.Zip,
            Path = _artifactPath,
            SizeBytes = new FileInfo(_artifactPath).Length,
        };

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = artifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = new FakeProcessRunner(),
            Tools = new NullToolProvider(),
            Logger = logger ?? new RecordingLogger(),
            WorkDirectory = Path.GetTempPath(),
            DryRun = dryRun,
            PublishedUrls = new Dictionary<string, string>(),
        };
    }

    private sealed class NullToolProvider : IToolProvider
    {
        public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("SftpTarget does not use IToolProvider.");

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("SftpTarget does not use IToolProvider.");
    }
}
