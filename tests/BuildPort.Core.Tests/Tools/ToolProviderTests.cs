using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Tools;

public sealed class ToolProviderTests : IDisposable
{
    private readonly string _cacheRoot =
        Path.Combine(Path.GetTempPath(), "buildport-tests-cache-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cacheRoot))
        {
            Directory.Delete(_cacheRoot, recursive: true);
        }
    }

    [Fact]
    public async Task GetToolPathAsync_ValidZipWithMatchingHash_ReturnsExecutablePath()
    {
        var zipBytes = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("fake-exe-content")));
        const string url = "https://example.test/tool.zip";
        var (provider, handler, _) = CreateProvider("tool-a", url, Sha256Hex(zipBytes));
        handler.SetResponse(url, zipBytes);

        var path = await provider.GetToolPathAsync("tool-a", CancellationToken.None);

        Assert.True(File.Exists(path));
        Assert.Equal("fake-exe-content", await File.ReadAllTextAsync(path));
        Assert.Single(handler.RequestedUrls);
    }

    [Fact]
    public async Task GetToolPathAsync_HashMismatch_ThrowsAndLeavesNoCacheGarbage()
    {
        var zipBytes = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("fake-exe-content")));
        const string url = "https://example.test/tool-mismatch.zip";
        const string wrongHash = "deadbeefdeadbeefdeadbeefdeadbeefdeadbeefdeadbeefdeadbeefdeadbeef";
        var (provider, handler, _) = CreateProvider("tool-b", url, wrongHash);
        handler.SetResponse(url, zipBytes);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.GetToolPathAsync("tool-b", CancellationToken.None));

        var toolCacheDir = Path.Combine(_cacheRoot, "tool-b");
        Assert.False(
            Directory.Exists(toolCacheDir) && Directory.EnumerateFileSystemEntries(toolCacheDir).Any(),
            "A failed hash check must not leave anything behind in the cache.");
    }

    [Fact]
    public async Task GetToolPathAsync_NoExpectedHash_DownloadsAndWarnsWithActualHash()
    {
        var zipBytes = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("fake-exe-content")));
        var actualHash = Sha256Hex(zipBytes);
        const string url = "https://example.test/tool-unpinned.zip";
        var (provider, handler, logger) = CreateProvider("tool-c", url, expectedSha256: null);
        handler.SetResponse(url, zipBytes);

        var path = await provider.GetToolPathAsync("tool-c", CancellationToken.None);

        Assert.True(File.Exists(path));
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning &&
                     entry.Message.Contains(actualHash, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetToolPathAsync_SecondCall_UsesCacheWithoutAnotherHttpRequest()
    {
        var zipBytes = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("fake-exe-content")));
        const string url = "https://example.test/tool-cache.zip";
        var (provider, handler, _) = CreateProvider("tool-d", url, Sha256Hex(zipBytes));
        handler.SetResponse(url, zipBytes);

        var first = await provider.GetToolPathAsync("tool-d", CancellationToken.None);
        var requestCountAfterFirst = handler.RequestedUrls.Count;
        var second = await provider.GetToolPathAsync("tool-d", CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Equal(1, requestCountAfterFirst);
        Assert.Equal(requestCountAfterFirst, handler.RequestedUrls.Count);
    }

    [Fact]
    public async Task GetToolPathAsync_PathOverride_ReturnsItWithoutDownloading()
    {
        var overrideDir = Path.Combine(_cacheRoot, "override");
        Directory.CreateDirectory(overrideDir);
        var overridePath = Path.Combine(overrideDir, "tool.exe");
        await File.WriteAllTextAsync(overridePath, "user-provided");

        var (provider, handler, _) = CreateProvider(
            "tool-e",
            "https://example.test/should-never-be-fetched.zip",
            expectedSha256: null,
            pathOverride: overridePath);

        var path = await provider.GetToolPathAsync("tool-e", CancellationToken.None);

        Assert.Equal(Path.GetFullPath(overridePath), path);
        Assert.Empty(handler.RequestedUrls);
    }

    [Fact]
    public async Task GetToolPathAsync_PathOverrideMissingFile_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(_cacheRoot, "nowhere", "tool.exe");
        var (provider, handler, _) = CreateProvider(
            "tool-f",
            "https://example.test/should-never-be-fetched.zip",
            expectedSha256: null,
            pathOverride: missingPath);

        await Assert.ThrowsAsync<FileNotFoundException>(() => provider.GetToolPathAsync("tool-f", CancellationToken.None));
        Assert.Empty(handler.RequestedUrls);
    }

    [Fact]
    public async Task GetToolPathAsync_ZipWithPathTraversalEntry_IsRejected()
    {
        var maliciousZip = BuildZip(("../escaped.exe", Encoding.UTF8.GetBytes("malicious")));
        const string url = "https://example.test/tool-evil.zip";
        var (provider, handler, _) = CreateProvider("tool-g", url, Sha256Hex(maliciousZip));
        handler.SetResponse(url, maliciousZip);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.GetToolPathAsync("tool-g", CancellationToken.None));
    }

    [Fact]
    public async Task IsInstalledAsync_NothingCachedAndNoOverride_ReturnsFalseWithoutHttpRequest()
    {
        var (provider, handler, _) = CreateProvider("tool-h", "https://example.test/tool-h.zip", expectedSha256: null);

        var installed = await provider.IsInstalledAsync("tool-h", CancellationToken.None);

        Assert.False(installed);
        Assert.Empty(handler.RequestedUrls);
    }

    [Fact]
    public async Task InstallToAsync_ExtractsWholeArchiveIntoChosenFolder_AndLeavesTheCacheEmpty()
    {
        var zipBytes = BuildZip(
            ("tool.exe", Encoding.UTF8.GetBytes("fake-exe-content")),
            ("lib/helper.dll", Encoding.UTF8.GetBytes("helper")));
        const string url = "https://example.test/tool-install.zip";
        var (provider, handler, _) = CreateProvider("tool-i", url, Sha256Hex(zipBytes));
        handler.SetResponse(url, zipBytes);
        var destination = Path.Combine(_cacheRoot, "chosen", "tool-i");

        var path = await provider.InstallToAsync("tool-i", destination, CancellationToken.None);

        Assert.Equal(Path.Combine(Path.GetFullPath(destination), "tool.exe"), path);
        Assert.Equal("fake-exe-content", await File.ReadAllTextAsync(path));
        Assert.True(File.Exists(Path.Combine(destination, "lib", "helper.dll")));
        Assert.False(Directory.Exists(Path.Combine(_cacheRoot, "tool-i")));
    }

    [Fact]
    public async Task InstallToAsync_ExistingInstall_IsOverwrittenInPlace_KeepingForeignFiles()
    {
        var first = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("v1")));
        var second = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("v2")));
        const string url = "https://example.test/tool-update.zip";
        var (provider, handler, _) = CreateProvider("tool-j", url, expectedSha256: null);
        var destination = Path.Combine(_cacheRoot, "chosen", "tool-j");

        handler.SetResponse(url, first);
        await provider.InstallToAsync("tool-j", destination, CancellationToken.None);
        await File.WriteAllTextAsync(Path.Combine(destination, "user-notes.txt"), "mine");
        handler.SetResponse(url, second);
        var path = await provider.InstallToAsync("tool-j", destination, CancellationToken.None);

        Assert.Equal("v2", await File.ReadAllTextAsync(path));
        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(destination, "user-notes.txt")));
    }

    [Fact]
    public async Task InstallToAsync_HashMismatch_ThrowsAndWritesNothingToTheChosenFolder()
    {
        var zipBytes = BuildZip(("tool.exe", Encoding.UTF8.GetBytes("x")));
        const string url = "https://example.test/tool-bad.zip";
        var (provider, handler, _) = CreateProvider("tool-k", url, new string('0', 64));
        handler.SetResponse(url, zipBytes);
        var destination = Path.Combine(_cacheRoot, "chosen", "tool-k");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.InstallToAsync("tool-k", destination, CancellationToken.None));

        Assert.False(Directory.Exists(destination));
    }

    /// <summary>
    /// Builds a ToolProvider wired to a fake HTTP handler and a fresh cache directory for one test.
    /// The tool definition registers the same source under every OS key so the test passes regardless
    /// of which OS it actually runs on.
    /// </summary>
    private (ToolProvider Provider, FakeHttpMessageHandler Handler, RecordingLogger Logger) CreateProvider(
        string toolId,
        string url,
        string? expectedSha256,
        string? pathOverride = null)
    {
        var source = new ToolSource { Url = url, ArchiveKind = ToolArchiveKind.Zip, ExpectedSha256 = expectedSha256 };
        var definition = new ToolDefinition
        {
            Id = toolId,
            DisplayName = toolId,
            ExecutableFileName = "tool.exe",
            RelativeExecutablePath = "tool.exe",
            Sources = new Dictionary<string, ToolSource>(StringComparer.OrdinalIgnoreCase)
            {
                ["windows"] = source,
                ["linux"] = source,
                ["osx"] = source,
            },
            ManualInstallHint = $"Install '{toolId}' manually.",
        };

        var registry = new Dictionary<string, ToolDefinition>(StringComparer.OrdinalIgnoreCase) { [toolId] = definition };
        var handler = new FakeHttpMessageHandler();
        var httpClient = new HttpClient(handler);
        var logger = new RecordingLogger();

        var overrides = pathOverride is null
            ? null
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [toolId] = pathOverride };

        var provider = new ToolProvider(registry, httpClient, logger, _cacheRoot, overrides);
        return (provider, handler, logger);
    }

    private static byte[] BuildZip(params (string EntryName, byte[] Content)[] entries)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entryName, content) in entries)
            {
                var entry = archive.CreateEntry(entryName);
                using var entryStream = entry.Open();
                entryStream.Write(content, 0, content.Length);
            }
        }

        return memory.ToArray();
    }

    private static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
