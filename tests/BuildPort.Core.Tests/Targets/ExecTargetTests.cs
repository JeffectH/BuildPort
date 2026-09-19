using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets;

public sealed class ExecTargetTests
{
    [Fact]
    public async Task PublishAsync_ExitCodeZero_ReturnsSuccess()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "all good");
        var context = CreateContext(runner, settings: new() { ["command"] = "butler" });

        var result = await new ExecTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
    }

    [Fact]
    public async Task PublishAsync_NonZeroExitCode_ReturnsFailure()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "boom");
        var context = CreateContext(runner, settings: new() { ["command"] = "butler" });

        var result = await new ExecTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("exited with code 1", result.Message);
    }

    [Fact]
    public async Task PublishAsync_SuccessOutputConfiguredButAbsent_FailsEvenThoughExitCodeIsZero()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "some unrelated line");
        var context = CreateContext(runner, settings: new()
        {
            ["command"] = "butler",
            ["success_output"] = "Upload complete",
        });

        var result = await new ExecTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("did not match", result.Message);
    }

    [Fact]
    public async Task PublishAsync_SuccessOutputConfiguredAndPresent_Succeeds()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "line one", "Upload complete", "line three");
        var context = CreateContext(runner, settings: new()
        {
            ["command"] = "butler",
            ["success_output"] = "Upload complete",
        });

        var result = await new ExecTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
    }

    [Fact]
    public async Task PublishAsync_VersionAndArtifactPlaceholders_SubstitutedInArguments()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var context = CreateContext(
            runner,
            settings: new()
            {
                ["command"] = "butler",
                ["args"] = new List<object?> { "push", "{artifact}", "--version", "{version}" },
            },
            artifact: new ResolvedArtifact
            {
                Name = "zip",
                Kind = ArtifactKind.Zip,
                Path = "C:/fake/build.zip",
                SizeBytes = 42,
            });

        await new ExecTarget().PublishAsync(context, CancellationToken.None);

        var invocation = Assert.Single(runner.Invocations);
        Assert.Equal(["push", "C:/fake/build.zip", "--version", "1.2.3"], invocation.Arguments);
    }

    [Fact]
    public async Task PublishAsync_SecretReferenceArgument_ResolvedInArgumentButNeverLogged()
    {
        var secretRef = new SecretRef(SecretRefKind.Keystore, "itch/token");
        var secrets = new FakeSecretResolver();
        secrets.Set(secretRef, "s3cr3t-token-value");

        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var logger = new RecordingLogger();

        var context = CreateContext(
            runner,
            settings: new()
            {
                ["command"] = "butler",
                ["args"] = new List<object?> { "--token", "keystore:itch/token" },
            },
            secrets: secrets,
            logger: logger);

        await new ExecTarget().PublishAsync(context, CancellationToken.None);

        var invocation = Assert.Single(runner.Invocations);
        Assert.Equal("s3cr3t-token-value", invocation.Arguments[1]);
        Assert.DoesNotContain("s3cr3t-token-value", logger.AllText);
    }

    [Fact]
    public async Task PublishAsync_DryRun_NeverInvokesProcessRunner()
    {
        var runner = new FakeProcessRunner();
        var context = CreateContext(runner, settings: new() { ["command"] = "butler" }, dryRun: true);

        var result = await new ExecTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task PreflightAsync_UnknownPlaceholder_ReturnsError()
    {
        var runner = new FakeProcessRunner();
        var context = CreateContext(runner, settings: new()
        {
            ["command"] = "butler",
            ["args"] = new List<object?> { "--flag", "{does_not_exist}" },
        });

        var result = await new ExecTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("does_not_exist"));
    }

    private static TargetContext CreateContext(
        FakeProcessRunner runner,
        Dictionary<string, object?> settings,
        ResolvedArtifact? artifact = null,
        FakeSecretResolver? secrets = null,
        RecordingLogger? logger = null,
        bool dryRun = false)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.2.3",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var definition = new TargetDefinition { Type = "exec", Name = "exec-target", Settings = settings };

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = artifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = runner,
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
            => throw new NotSupportedException("ExecTarget does not use IToolProvider.");

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("ExecTarget does not use IToolProvider.");
    }
}
