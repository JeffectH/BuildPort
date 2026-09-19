using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets;

/// <summary>
/// Covers what GoogleDriveTarget can be exercised for without a network call: settings parsing,
/// the dry-run branch, and the service-account/Shared-Drive quota preflight check. Everything
/// past that point (<c>DriveService.Files.Get</c>/<c>Create</c>) talks to the real Google API and
/// is out of scope here - see the report for the seam that would be needed to fake it.
/// </summary>
public sealed class GoogleDriveTargetTests : IDisposable
{
    private const string ServiceAccountJson =
        """{"type":"service_account","client_email":"buildport@example.iam.gserviceaccount.com"}""";

    private readonly string _artifactPath;
    private readonly SecretRef _credentialsRef = new(SecretRefKind.Environment, "BUILDPORT_TEST_GDRIVE_CREDENTIALS");

    public GoogleDriveTargetTests()
    {
        _artifactPath = Path.Combine(Path.GetTempPath(), $"buildport-gdrive-test-{Guid.NewGuid():N}.zip");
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
    public async Task PublishAsync_DryRun_ReturnsSuccessWithoutTouchingCredentials()
    {
        var logger = new RecordingLogger();
        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            logger: logger,
            dryRun: true);

        var result = await new GoogleDriveTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Contains(logger.Messages, m => m.Contains("dry-run") && m.Contains("folder-1") && m.Contains("game.zip"));

        // DryRun must return before resolving any secret - the credentials ref was never even asked for.
        var secrets = (FakeSecretResolver)context.Secrets;
        Assert.Empty(secrets.Requests);
    }

    [Fact]
    public async Task PublishAsync_DryRun_ArtifactIsDirectory_FailsBeforeDryRunCheck()
    {
        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            dryRun: true,
            artifact: new ResolvedArtifact { Name = "build", Kind = ArtifactKind.Directory, Path = Path.GetTempPath(), SizeBytes = 0 });

        var result = await new GoogleDriveTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("directory", result.Message);
    }

    [Fact]
    public async Task PreflightAsync_MissingArtifact_ReturnsError()
    {
        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            hasArtifact: false);

        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("no artifact configured"));
    }

    [Fact]
    public async Task PreflightAsync_MissingRequiredSetting_ReturnsErrorNotException()
    {
        var context = CreateContext(new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1" });

        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("file_name"));
    }

    [Fact]
    public async Task PreflightAsync_CredentialsSecretNotConfigured_ReturnsErrorNotException()
    {
        var context = CreateContext(new()
        {
            ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS_MISSING",
            ["folder_id"] = "folder-1",
            ["file_name"] = "game.zip",
        });

        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("BUILDPORT_TEST_GDRIVE_CREDENTIALS_MISSING"));
    }

    [Fact]
    public async Task PreflightAsync_CredentialsNotValidJson_ReturnsErrorMentioningJson()
    {
        var secrets = new FakeSecretResolver();
        secrets.Set(_credentialsRef, "not-json-at-all");

        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            secrets: secrets);

        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("not valid JSON"));
    }

    [Fact]
    public async Task PreflightAsync_CredentialsMissingTypeField_ReturnsErrorMentioningType()
    {
        var secrets = new FakeSecretResolver();
        secrets.Set(_credentialsRef, """{"client_email":"buildport@example.iam.gserviceaccount.com"}""");

        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            secrets: secrets);

        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("'type' field"));
    }

    [Fact]
    public async Task PreflightAsync_ServiceAccountWithoutSharedDrive_FailsWithQuotaExplanationBeforeNetworkCall()
    {
        var secrets = new FakeSecretResolver();
        secrets.Set(_credentialsRef, ServiceAccountJson);

        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            secrets: secrets);

        // No fake transport is wired in here at all - if this test reached the real Drive API it
        // would fail with a network/credential error instead of the quota message asserted below.
        var result = await new GoogleDriveTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e =>
            e.Contains("no storage quota") &&
            e.Contains("buildport@example.iam.gserviceaccount.com") &&
            e.Contains("shared_drive"));
    }

    [Fact]
    public async Task PublishAsync_ServiceAccountWithoutSharedDrive_FailsWithQuotaExplanationBeforeNetworkCall()
    {
        var secrets = new FakeSecretResolver();
        secrets.Set(_credentialsRef, ServiceAccountJson);

        var context = CreateContext(
            new() { ["credentials"] = "env:BUILDPORT_TEST_GDRIVE_CREDENTIALS", ["folder_id"] = "folder-1", ["file_name"] = "game.zip" },
            secrets: secrets);

        var result = await new GoogleDriveTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("no storage quota", result.Message);
        Assert.Contains("shared_drive", result.Message);
    }

    private TargetContext CreateContext(
        Dictionary<string, object?> settings,
        RecordingLogger? logger = null,
        bool dryRun = false,
        FakeSecretResolver? secrets = null,
        bool hasArtifact = true,
        ResolvedArtifact? artifact = null)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.2.3",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var definition = new TargetDefinition { Type = "google-drive", Name = "gdrive-target", Settings = settings };

        var resolvedArtifact = !hasArtifact
            ? null
            : artifact ?? new ResolvedArtifact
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
            Artifact = resolvedArtifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = new NullProcessRunner(),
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
            => throw new NotSupportedException("GoogleDriveTarget does not use IToolProvider.");

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("GoogleDriveTarget does not use IToolProvider.");
    }

    private sealed class NullProcessRunner : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(
            ProcessSpec spec, Func<string, CancellationToken, Task<string?>>? onLine, CancellationToken cancellationToken)
            => throw new NotSupportedException("GoogleDriveTarget does not use IProcessRunner.");
    }
}
