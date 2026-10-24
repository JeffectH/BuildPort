using System.Text;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets.Vk;

public sealed class VkTargetTests : IDisposable
{
    private readonly string _rootDir;
    private readonly string _buildDir;
    private readonly string _assemblyDir;
    private readonly SecretRef _tokenRef = new(SecretRefKind.Environment, "BUILDPORT_TEST_VK_TOKEN");

    public VkTargetTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), $"buildport-vk-test-{Guid.NewGuid():N}");
        _buildDir = Path.Combine(_rootDir, "build");
        _assemblyDir = Path.Combine(_rootDir, "assembly");
        Directory.CreateDirectory(_buildDir);
        Directory.CreateDirectory(_assemblyDir);
        File.WriteAllText(Path.Combine(_buildDir, "game.exe"), "fake build output");
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDir))
        {
            Directory.Delete(_rootDir, recursive: true);
        }
    }

    [Fact]
    public async Task PublishAsync_SuccessfulRun_UsesExactVendorCommandLineAndWorkingDirectory()
    {
        WriteBuildIni(GameId: "0.1234567", GameTitle: "Skyline Rally", DistribName: "0_1234567");

        const string token = "s3cr3t-vk-token-value";
        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, token);

        var processes = new FakeProcessRunner();
        processes.Enqueue(0);

        var tools = new StubToolProvider(installed: true, path: @"C:\tools\bstool\bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, processes: processes, tools: tools);

        var result = await new VkTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Single(processes.Invocations);

        var spec = processes.Invocations[0];
        Assert.Equal(@"C:\tools\bstool\bstool.exe", spec.FileName);
        Assert.Equal(_assemblyDir, spec.WorkingDirectory);

        var expectedAssemblyArg = _assemblyDir + Path.DirectorySeparatorChar;
        var expectedSrcArg = "-src=" + _buildDir + Path.DirectorySeparatorChar;

        Assert.Equal(
            [expectedAssemblyArg, expectedSrcArg, $"-token={token}", "-skipselfupdate", "-skipuseractionurl"],
            spec.Arguments);
    }

    [Fact]
    public async Task PublishAsync_NonZeroExitCode_ReturnsFailureWithExitCode()
    {
        WriteBuildIni(GameId: "1", GameTitle: "T", DistribName: "d");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var processes = new FakeProcessRunner();
        processes.Enqueue(-1073741510);

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, processes: processes, tools: tools);

        var result = await new VkTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("-1073741510", result.Message);
    }

    [Fact]
    public async Task PublishAsync_TokenNeverAppearsInLog()
    {
        WriteBuildIni(GameId: "1", GameTitle: "T", DistribName: "d");

        const string token = "s3cr3t-vk-token-value";
        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, token);

        var redactor = new SecretRedactor();
        redactor.Register(token);
        var logger = new RecordingLogger(redactor);

        var processes = new FakeProcessRunner();
        processes.Enqueue(0);

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, processes: processes, tools: tools, logger: logger);

        var result = await new VkTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.DoesNotContain(token, logger.AllText, StringComparison.Ordinal);
        Assert.False(redactor.ContainsSecret(logger.AllText));
    }

    [Fact]
    public async Task PublishAsync_DryRun_DoesNotCallProcessRunner()
    {
        WriteBuildIni(GameId: "1", GameTitle: "T", DistribName: "d");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var processes = new FakeProcessRunner();
        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, processes: processes, tools: tools, dryRun: true);

        var result = await new VkTarget().PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Empty(processes.Invocations);
        Assert.Empty(secrets.Requests);
    }

    [Fact]
    public async Task PreflightAsync_ReadsUtf16BuildIni_ShowsGameIdAndGameTitleInDetails()
    {
        WriteBuildIni(GameId: "0.1234567", GameTitle: "Skyline Rally", DistribName: "0_1234567");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Contains(result.Details, d => d.Contains("GameId") && d.Contains("0.1234567"));
        Assert.Contains(result.Details, d => d.Contains("GameTitle") && d.Contains("Skyline Rally"));
        Assert.Contains(result.Details, d => d.Contains("DistribName") && d.Contains("0_1234567"));
    }

    [Fact]
    public async Task PreflightAsync_NoBuildIni_ReturnsError()
    {
        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("build.ini"));
    }

    [Fact]
    public async Task PreflightAsync_BuildIniWithoutGameId_ReturnsError()
    {
        WriteBuildIniRaw("GameTitle=Something\nDistribName=d\n");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("GameId"));
    }

    [Fact]
    public async Task PreflightAsync_BuildIniHasPlaintextToken_WarnsWithoutExposingValue()
    {
        const string leakedToken = "0f0f0f0f1e1e1e1e2d2d2d2d3c3c3c3c4b4b4b4b5a5a5a5a69696969787878aa";
        WriteBuildIniRaw($"GameId=1\nGameTitle=T\nDistribName=d\nToken={leakedToken}\n");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Contains(result.Warnings, w => w.Contains("Token"));
        Assert.DoesNotContain(result.Warnings, w => w.Contains(leakedToken));
    }

    [Fact]
    public async Task PreflightAsync_ArtifactInsideAssemblyDir_ReturnsError()
    {
        WriteBuildIni(GameId: "1", GameTitle: "T", DistribName: "d");

        var nestedBuildDir = Path.Combine(_assemblyDir, "nested-build");
        Directory.CreateDirectory(nestedBuildDir);
        File.WriteAllText(Path.Combine(nestedBuildDir, "game.exe"), "x");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var artifact = new ResolvedArtifact
        {
            Name = "vk_build",
            Kind = ArtifactKind.Directory,
            Path = nestedBuildDir,
            SizeBytes = 1,
        };

        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools, artifact: artifact);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("overlap"));
    }

    [Fact]
    public async Task PreflightAsync_ZipArtifact_ReturnsError()
    {
        WriteBuildIni(GameId: "1", GameTitle: "T", DistribName: "d");

        var zipPath = Path.Combine(_rootDir, "build.zip");
        File.WriteAllText(zipPath, "not a real zip, just a stand-in for the test");

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "some-token");

        var tools = new StubToolProvider(installed: true, path: "bstool.exe");
        var artifact = new ResolvedArtifact
        {
            Name = "vk_build",
            Kind = ArtifactKind.Zip,
            Path = zipPath,
            SizeBytes = new FileInfo(zipPath).Length,
        };

        var context = CreateContext(DefaultSettings(), secrets: secrets, tools: tools, artifact: artifact);

        var result = await new VkTarget().PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("directory"));
    }

    private Dictionary<string, object?> DefaultSettings() => new()
    {
        ["token"] = "env:BUILDPORT_TEST_VK_TOKEN",
        ["assembly_dir"] = _assemblyDir,
    };

    private void WriteBuildIni(string GameId, string GameTitle, string DistribName)
        => WriteBuildIniRaw($"GameId={GameId}\nGameTitle={GameTitle}\nDistribName={DistribName}\n");

    private void WriteBuildIniRaw(string content)
        => File.WriteAllText(Path.Combine(_assemblyDir, "build.ini"), content, Encoding.Unicode);

    private TargetContext CreateContext(
        Dictionary<string, object?> settings,
        FakeSecretResolver? secrets = null,
        FakeProcessRunner? processes = null,
        StubToolProvider? tools = null,
        RecordingLogger? logger = null,
        ResolvedArtifact? artifact = null,
        bool dryRun = false)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.2.3",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var definition = new TargetDefinition { Type = "vk", Name = "vk-target", Settings = settings };

        var resolvedArtifact = artifact ?? new ResolvedArtifact
        {
            Name = "vk_build",
            Kind = ArtifactKind.Directory,
            Path = _buildDir,
            SizeBytes = new DirectoryInfo(_buildDir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length),
        };

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = resolvedArtifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = processes ?? new FakeProcessRunner(),
            Tools = tools ?? new StubToolProvider(installed: true, path: "bstool.exe"),
            Logger = logger ?? new RecordingLogger(),
            WorkDirectory = Path.GetTempPath(),
            DryRun = dryRun,
            PublishedUrls = new Dictionary<string, string>(),
        };
    }

    private sealed class StubToolProvider(bool installed, string path) : IToolProvider
    {
        public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
            => Task.FromResult(path);

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => Task.FromResult(installed);
    }
}
