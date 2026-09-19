using System.Text;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Diagnostics;

public sealed class SecretLeakScannerTests : IDisposable
{
    private readonly string _root;

    public SecretLeakScannerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"buildport-scanner-test-{Guid.NewGuid():N}");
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
    public async Task ScanAsync_Utf16BuildIniWithToken_IsFound()
    {
        // VK Play's own tool writes build.ini as UTF-16 with a BOM - Encoding.Unicode matches that exactly.
        var path = Path.Combine(_root, "build.ini");
        File.WriteAllText(
            path,
            "GameId=42\r\nGameTitle=Test Game\r\nToken=abc123secrettoken\r\n",
            Encoding.Unicode);

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Contains(findings, f => f.FilePath == path && f.Line == 3 && f.Description.Contains("Token"));
    }

    [Fact]
    public async Task ScanAsync_LogFileWithTokenArgument_IsFound()
    {
        var path = Path.Combine(_root, "main.log");
        File.WriteAllText(
            path,
            "Starting upload\r\n" +
            "Running: bstool.exe C:\\assembly\\ -src=C:\\build\\ -token=abcdef0123456789 -skipselfupdate\r\n" +
            "Done\r\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Contains(findings, f => f.FilePath == path && f.Line == 2 && f.Description.Contains("-token="));
    }

    [Fact]
    public async Task ScanAsync_ConfigVdfUnderConfigFolder_IsFound()
    {
        var configDir = Path.Combine(_root, "config");
        Directory.CreateDirectory(configDir);
        var path = Path.Combine(configDir, "config.vdf");
        File.WriteAllText(
            path,
            "\"InstallConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t}\n\t}\n}\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Contains(findings, f => f.FilePath == path && f.Line is null && f.Description.Contains("steamcmd"));
    }

    [Fact]
    public async Task ScanAsync_ConfigVdfOutsideConfigFolder_IsNotFlaggedAsSteamSession()
    {
        var path = Path.Combine(_root, "config.vdf");
        File.WriteAllText(path, "\"AppBuild\"\n{\n}\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.DoesNotContain(findings, f => f.Description.Contains("steamcmd"));
    }

    [Fact]
    public async Task ScanAsync_PrivateKeyPem_IsFound()
    {
        var path = Path.Combine(_root, "deploy.pem");
        File.WriteAllText(
            path,
            "-----BEGIN RSA PRIVATE KEY-----\n" +
            "MIIEowIBAAKCAQEAnotarealkeyvaluejustatestjustatestjustatest==\n" +
            "-----END RSA PRIVATE KEY-----\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Contains(findings, f => f.FilePath == path && f.Line == 1 && f.Description.Contains("Private key"));
    }

    [Fact]
    public async Task ScanAsync_NeverIncludesTheSecretValueItself()
    {
        const string secretValue = "sk_live_51ThisIsAFakeStripeSecretKeyForTesting0000";

        var buildIniPath = Path.Combine(_root, "build.ini");
        File.WriteAllText(buildIniPath, $"Token={secretValue}\r\n", Encoding.Unicode);

        var hexPath = Path.Combine(_root, "notes.txt");
        File.WriteAllText(
            hexPath,
            $"api_key = deadbeefdeadbeefdeadbeefdeadbeefdeadbeef\n# {secretValue}\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.NotEmpty(findings);
        foreach (var finding in findings)
        {
            Assert.DoesNotContain(secretValue, finding.Description, StringComparison.Ordinal);
            Assert.DoesNotContain(secretValue, finding.Remediation, StringComparison.Ordinal);
            Assert.DoesNotContain("deadbeefdeadbeefdeadbeefdeadbeefdeadbeef", finding.Description, StringComparison.Ordinal);
            Assert.DoesNotContain("deadbeefdeadbeefdeadbeefdeadbeefdeadbeef", finding.Remediation, StringComparison.Ordinal);
            Assert.DoesNotContain("abc123secrettoken", finding.Description, StringComparison.Ordinal);
            Assert.DoesNotContain("abc123secrettoken", finding.Remediation, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ScanAsync_CleanDirectory_ReturnsNoFindings()
    {
        File.WriteAllText(Path.Combine(_root, "readme.txt"), "Nothing to see here.\n");
        File.WriteAllText(Path.Combine(_root, "build.ini"), "GameId=42\r\nGameTitle=Test Game\r\n", Encoding.Unicode);
        Directory.CreateDirectory(Path.Combine(_root, "output"));
        File.WriteAllText(Path.Combine(_root, "output", "notes.log"), "build finished ok\n");

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Empty(findings);
    }

    [Fact]
    public async Task ScanAsync_BinaryFileWithCandidateExtension_ProducesNoFindingsAndDoesNotThrow()
    {
        // A .log extension makes this a scan candidate; the content is what must save it from
        // being read as (garbled) text and matched against the heuristics below.
        var path = Path.Combine(_root, "engine.log");
        var binary = new byte[2048];
        new Random(42).NextBytes(binary);
        binary[0] = 0x00;
        binary[1] = 0x01;
        binary[2] = 0x02;
        File.WriteAllBytes(path, binary);

        var findings = await new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, CancellationToken.None);

        Assert.Empty(findings);
    }

    [Fact]
    public async Task ScanAsync_LogsWhenAFileCouldNotBeScanned()
    {
        var path = Path.Combine(_root, "engine.log");
        File.WriteAllBytes(path, [0x00, 0x01, 0x02, 0x03, 0x04, 0x05]);

        var logger = new RecordingLogger();
        await new SecretLeakScanner(logger).ScanAsync(_root, CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("could not be scanned"));
    }

    [Fact]
    public async Task ScanAsync_Cancellation_StopsTheScan()
    {
        File.WriteAllText(Path.Combine(_root, "build.ini"), "Token=abc123secrettoken\r\n", Encoding.Unicode);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new SecretLeakScanner(new RecordingLogger()).ScanAsync(_root, cts.Token));
    }

    [Fact]
    public async Task ScanAsync_MissingRootPath_ReturnsEmptyAndWarnsInsteadOfThrowing()
    {
        var logger = new RecordingLogger();
        var missingPath = Path.Combine(_root, "does-not-exist");

        var findings = await new SecretLeakScanner(logger).ScanAsync(missingPath, CancellationToken.None);

        Assert.Empty(findings);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
    }
}
