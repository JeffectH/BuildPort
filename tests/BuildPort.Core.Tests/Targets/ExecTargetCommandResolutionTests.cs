using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets;

/// <summary>
/// Regression: PATH lookup appended a PATHEXT extension to every candidate and never probed the
/// bare name. PATHEXT does not contain an empty entry, so a command written the normal Windows way
/// - "butler.exe" - was only ever probed as "butler.exe.COM"/"butler.exe.EXE" and always reported
/// missing. Found by running a real release end to end, not by the unit tests.
/// </summary>
public sealed class ExecTargetCommandResolutionTests : IDisposable
{
    private readonly string _binDirectory =
        Path.Combine(Path.GetTempPath(), $"buildport-path-{Guid.NewGuid():N}");

    private readonly string? _originalPath = Environment.GetEnvironmentVariable("PATH");

    public ExecTargetCommandResolutionTests()
    {
        Directory.CreateDirectory(_binDirectory);
        Environment.SetEnvironmentVariable("PATH", $"{_binDirectory}{Path.PathSeparator}{_originalPath}");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _originalPath);

        if (Directory.Exists(_binDirectory))
        {
            Directory.Delete(_binDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData("tool.bat")]
    [InlineData("tool.exe")]
    public async Task PreflightAsync_CommandOnPathWrittenWithItsExtension_IsFound(string fileName)
    {
        File.WriteAllText(Path.Combine(_binDirectory, fileName), "placeholder");

        var result = await new ExecTarget().PreflightAsync(CreateContext(fileName), CancellationToken.None);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));
    }

    [Fact]
    public async Task PreflightAsync_CommandNotOnPath_ReportsAnActionableError()
    {
        var result = await new ExecTarget()
            .PreflightAsync(CreateContext("definitely-not-installed-tool"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Contains("definitely-not-installed-tool", StringComparison.Ordinal));
    }

    private static TargetContext CreateContext(string command) => new()
    {
        Manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        },
        Definition = new TargetDefinition
        {
            Type = "exec",
            Name = "exec-target",
            Settings = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["command"] = command,
                ["args"] = new List<object?> { "--version" },
            },
        },
        Artifact = null,
        Secrets = new PathResolutionSecretResolver(),
        Processes = new FakeProcessRunner(),
        Tools = new UnusedToolProvider(),
        Logger = new RecordingLogger(),
        WorkDirectory = Path.GetTempPath(),
        DryRun = false,
        PublishedUrls = new Dictionary<string, string>(StringComparer.Ordinal),
    };

    private sealed class PathResolutionSecretResolver : ISecretResolver
    {
        public Task<string?> ResolveAsync(SecretRef secretRef, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    private sealed class UnusedToolProvider : IToolProvider
    {
        public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("ExecTarget does not use IToolProvider.");

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("ExecTarget does not use IToolProvider.");
    }
}
