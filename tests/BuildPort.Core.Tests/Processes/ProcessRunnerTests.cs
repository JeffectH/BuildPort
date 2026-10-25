using BuildPort.Core.Diagnostics;
using BuildPort.Core.Processes;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Processes;

/// <summary>
/// Exercises <see cref="ProcessRunner"/> against real, already-installed, cross-platform commands
/// (the "dotnet" host that is running the tests, and "ping") instead of a vendor binary, since none
/// of steamcmd/buildtool/bstool ship in this repository.
/// </summary>
public sealed class ProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_SuccessfulCommand_ReturnsZeroExitCodeAndOutput()
    {
        var logger = new RecordingLogger();
        var runner = new ProcessRunner(logger, new SecretRedactor());
        var spec = new ProcessSpec
        {
            FileName = ResolveDotnetPath(),
            Arguments = ["--version"],
        };

        var result = await runner.RunAsync(spec, onLine: null, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Succeeded);
        Assert.NotEmpty(result.OutputLines);
    }

    [Fact]
    public async Task RunAsync_InvalidArgument_ReturnsNonZeroExitCode()
    {
        var logger = new RecordingLogger();
        var runner = new ProcessRunner(logger, new SecretRedactor());
        var spec = new ProcessSpec
        {
            FileName = ResolveDotnetPath(),
            Arguments = ["exec", "buildport-tests-no-such-assembly.dll"],
        };

        var result = await runner.RunAsync(spec, onLine: null, CancellationToken.None);

        Assert.NotEqual(0, result.ExitCode);
    }

    [Fact]
    public async Task RunAsync_OnLineCallback_IsInvokedForEveryLine()
    {
        var logger = new RecordingLogger();
        var runner = new ProcessRunner(logger, new SecretRedactor());
        var spec = new ProcessSpec
        {
            FileName = ResolveDotnetPath(),
            Arguments = ["--info"],
        };

        var seenLines = new List<string>();

        var result = await runner.RunAsync(
            spec,
            onLine: (line, _) =>
            {
                seenLines.Add(line);
                return Task.FromResult<string?>(null);
            },
            CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(result.OutputLines.Count, seenLines.Count);
        Assert.True(seenLines.Count > 1, "Expected 'dotnet --info' to produce more than one output line.");
    }

    [Fact]
    public async Task RunAsync_RegisteredSecretInArguments_NeverAppearsInLogOrOutput()
    {
        const string secret = "supersecrettoken-1234567890";

        var redactor = new SecretRedactor();
        redactor.Register(secret);
        var logger = new RecordingLogger(redactor);
        var runner = new ProcessRunner(logger, redactor);

        // "dotnet exec <missing file>" fails fast and echoes the bad path back in its stderr line,
        // which doubles as a real leak channel for both the logged command and the captured output.
        var spec = new ProcessSpec
        {
            FileName = ResolveDotnetPath(),
            Arguments = ["exec", $"{secret}.dll"],
        };

        var result = await runner.RunAsync(spec, onLine: null, CancellationToken.None);

        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(secret, logger.AllText, StringComparison.Ordinal);
        Assert.All(result.OutputLines, line => Assert.DoesNotContain(secret, line, StringComparison.Ordinal));
        Assert.False(redactor.ContainsSecret(logger.AllText));
        Assert.False(redactor.ContainsSecret(string.Join('\n', result.OutputLines)));
    }

    [Fact]
    public async Task RunAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var logger = new RecordingLogger();
        var runner = new ProcessRunner(logger, new SecretRedactor());
        var (fileName, arguments) = LongRunningPingCommand();
        var spec = new ProcessSpec { FileName = fileName, Arguments = arguments };

        using var cts = new CancellationTokenSource();
        var runTask = runner.RunAsync(spec, onLine: null, cts.Token);

        // Let the process actually start before pulling the rug out from under it.
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask);
    }

    [Fact]
    public async Task RunAsync_ExecutableDoesNotExist_ThrowsMeaningfulException()
    {
        var logger = new RecordingLogger();
        var runner = new ProcessRunner(logger, new SecretRedactor());
        var spec = new ProcessSpec
        {
            FileName = "buildport-tests-executable-that-does-not-exist.exe",
            Arguments = [],
            WorkingDirectory = Path.GetTempPath(),
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync(spec, onLine: null, CancellationToken.None));

        Assert.Contains("buildport-tests-executable-that-does-not-exist.exe", exception.Message);
    }

    /// <summary>
    /// Resolves a "dotnet" executable to run as a stand-in vendor tool: the test host's own process
    /// when it is the dotnet muxer, otherwise the first "dotnet"/"dotnet.exe" found on PATH.
    /// </summary>
    private static string ResolveDotnetPath()
    {
        var processPath = Environment.ProcessPath;
        if (processPath is not null &&
            string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        var exeName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        var pathEntries = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);
        foreach (var directory in pathEntries)
        {
            var candidate = Path.Combine(directory, exeName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException(
            "Could not locate a 'dotnet' executable via Environment.ProcessPath or PATH for this test run.");
    }

    private static (string FileName, string[] Arguments) LongRunningPingCommand()
        => OperatingSystem.IsWindows()
            ? ("ping", ["-n", "60", "127.0.0.1"])
            : ("ping", ["-c", "60", "127.0.0.1"]);
}
