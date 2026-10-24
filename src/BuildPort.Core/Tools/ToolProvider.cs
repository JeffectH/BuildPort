using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BuildPort.Core.Diagnostics;

namespace BuildPort.Core.Tools;

/// <summary>
/// Resolves vendor tools to an absolute executable path: a user-supplied path is used as-is,
/// otherwise the tool is downloaded once into a per-tool, per-source cache directory and reused.
/// </summary>
public sealed class ToolProvider : IToolProvider
{
    private readonly IReadOnlyDictionary<string, ToolDefinition> _registry;
    private readonly HttpClient _httpClient;
    private readonly IBuildPortLogger _logger;
    private readonly string _cacheRoot;
    private readonly IReadOnlyDictionary<string, string> _pathOverrides;

    public ToolProvider(
        IReadOnlyDictionary<string, ToolDefinition> registry,
        HttpClient httpClient,
        IBuildPortLogger logger,
        string cacheRoot,
        IReadOnlyDictionary<string, string>? pathOverrides = null)
    {
        _registry = registry;
        _httpClient = httpClient;
        _logger = logger;
        _cacheRoot = cacheRoot;
        _pathOverrides = pathOverrides ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
    {
        if (_pathOverrides.TryGetValue(toolId, out var overridePath))
        {
            if (!File.Exists(overridePath))
            {
                throw new FileNotFoundException(
                    $"Tool '{toolId}' is configured to use '{overridePath}', but that file does not exist. " +
                    "Fix the configured path, or remove the override so BuildPort can download it.",
                    overridePath);
            }

            return Path.GetFullPath(overridePath);
        }

        var definition = GetDefinition(toolId);

        var cached = FindCachedExecutable(definition);
        if (cached is not null)
        {
            return cached;
        }

        var osKey = CurrentOsKey();
        if (!definition.Sources.TryGetValue(osKey, out var source))
        {
            throw new InvalidOperationException(
                $"'{definition.DisplayName}' has no automatic download for '{osKey}' and no path configured for it " +
                $"is configured. {definition.ManualInstallHint}");
        }

        if (source.ArchiveKind == ToolArchiveKind.TarGz)
        {
            // .tar.gz needs a real tar implementation to unpack reliably (permissions, symlinks,
            // long names); the BCL's System.IO.Compression only gives us gzip + zip, and a hand-rolled
            // tar reader is not something to trust with an executable. Zip-only is the honest line.
            throw new NotSupportedException(
                $"'{definition.DisplayName}' ships as a .tar.gz archive on '{osKey}'. BuildPort can only " +
                $"unpack zip archives automatically. Download and extract it yourself from {source.Url}, " +
                "then set the tool's path on its target in the manifest (steamcmd_path, buildtool_path or bstool_path).");
        }

        return await DownloadAndInstallAsync(definition, source, cancellationToken);
    }

    /// <summary>
    /// Downloads a tool into a folder the user chose, instead of the private cache, and returns the executable's
    /// path. Existing files in the folder are overwritten, so installing again updates the tool in place.
    /// </summary>
    public async Task<string> InstallToAsync(string toolId, string destinationDirectory, CancellationToken cancellationToken)
    {
        var definition = GetDefinition(toolId);
        var osKey = CurrentOsKey();
        if (!definition.Sources.TryGetValue(osKey, out var source))
        {
            throw new InvalidOperationException(
                $"'{definition.DisplayName}' has no automatic download for '{osKey}'. {definition.ManualInstallHint}");
        }

        if (source.ArchiveKind == ToolArchiveKind.TarGz)
        {
            throw new NotSupportedException(
                $"'{definition.DisplayName}' ships as a .tar.gz archive on '{osKey}'. BuildPort can only unpack zip " +
                $"archives automatically. Download and extract it yourself from {source.Url}.");
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"buildport-{definition.Id}-{Guid.NewGuid():N}.download");
        var tempExtractDirectory = Path.Combine(Path.GetTempPath(), $"buildport-{definition.Id}-{Guid.NewGuid():N}");

        try
        {
            await DownloadAndVerifyAsync(definition, source, tempFile, cancellationToken);

            var fullDestination = Path.GetFullPath(destinationDirectory);
            Directory.CreateDirectory(fullDestination);

            if (source.ArchiveKind == ToolArchiveKind.None)
            {
                var target = Path.Combine(fullDestination, definition.RelativeExecutablePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(tempFile, target, overwrite: true);
                return target;
            }

            Directory.CreateDirectory(tempExtractDirectory);
            ExtractZipSafely(tempFile, tempExtractDirectory);

            if (!File.Exists(Path.Combine(tempExtractDirectory, definition.RelativeExecutablePath)))
            {
                throw new InvalidOperationException(
                    $"'{definition.DisplayName}' archive from {source.Url} did not contain the expected " +
                    $"executable at '{definition.RelativeExecutablePath}'.");
            }

            CopyTree(tempExtractDirectory, fullDestination);
            return Path.Combine(fullDestination, definition.RelativeExecutablePath);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }

            if (Directory.Exists(tempExtractDirectory))
            {
                Directory.Delete(tempExtractDirectory, recursive: true);
            }
        }
    }

    private static void CopyTree(string sourceDirectory, string destinationDirectory)
    {
        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, file)), overwrite: true);
        }
    }

    public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
    {
        if (_pathOverrides.TryGetValue(toolId, out var overridePath))
        {
            return Task.FromResult(File.Exists(overridePath));
        }

        var definition = GetDefinition(toolId);
        return Task.FromResult(FindCachedExecutable(definition) is not null);
    }

    private ToolDefinition GetDefinition(string toolId)
        => _registry.TryGetValue(toolId, out var definition)
            ? definition
            : throw new ArgumentException(
                $"Unknown tool id '{toolId}'. Known tools: {string.Join(", ", _registry.Keys)}.",
                nameof(toolId));

    private static string CurrentOsKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return "windows";
        }

        if (OperatingSystem.IsLinux())
        {
            return "linux";
        }

        if (OperatingSystem.IsMacOS())
        {
            return "osx";
        }

        throw new PlatformNotSupportedException(
            "BuildPort only knows vendor tool download sources for Windows, Linux and macOS.");
    }

    private string ToolCacheDirectory(string toolId) => Path.Combine(_cacheRoot, toolId);

    /// <summary>
    /// Cache layout is &lt;cacheRoot&gt;/&lt;toolId&gt;/&lt;versionTag&gt;/..., one folder per source that was
    /// ever successfully downloaded and verified. Any folder still present is trusted as verified: a
    /// download that fails partway through never gets moved into this location (see DownloadAndInstallAsync).
    /// </summary>
    private string? FindCachedExecutable(ToolDefinition definition)
    {
        var toolDirectory = ToolCacheDirectory(definition.Id);
        if (!Directory.Exists(toolDirectory))
        {
            return null;
        }

        foreach (var versionDirectory in Directory.EnumerateDirectories(toolDirectory))
        {
            var candidate = Path.Combine(versionDirectory, definition.RelativeExecutablePath);
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    private async Task<string> DownloadAndInstallAsync(
        ToolDefinition definition,
        ToolSource source,
        CancellationToken cancellationToken)
    {
        var versionDirectory = Path.Combine(ToolCacheDirectory(definition.Id), VersionTagFor(source));

        // Both the raw download and its extraction happen under a temp name first. Only after the
        // hash check (and, for archives, a successful extraction) succeeds does anything land at
        // versionDirectory - so an interrupted or failed download can never look like a valid cache hit.
        var tempFile = Path.Combine(Path.GetTempPath(), $"buildport-{definition.Id}-{Guid.NewGuid():N}.download");
        var tempExtractDirectory = Path.Combine(Path.GetTempPath(), $"buildport-{definition.Id}-{Guid.NewGuid():N}");

        try
        {
            await DownloadAndVerifyAsync(definition, source, tempFile, cancellationToken);

            Directory.CreateDirectory(Path.GetDirectoryName(versionDirectory)!);

            if (source.ArchiveKind == ToolArchiveKind.None)
            {
                InstallSingleFile(definition, tempFile, versionDirectory);
            }
            else
            {
                InstallZip(definition, source, tempFile, tempExtractDirectory, versionDirectory);
            }

            return Path.GetFullPath(Path.Combine(versionDirectory, definition.RelativeExecutablePath));
        }
        finally
        {
            // Whatever happened, nothing under these temp names should survive - success moves the
            // real payload out of tempExtractDirectory before this runs, failure must leave no trace.
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }

            if (Directory.Exists(tempExtractDirectory))
            {
                Directory.Delete(tempExtractDirectory, recursive: true);
            }
        }
    }

    private async Task DownloadAndVerifyAsync(
        ToolDefinition definition, ToolSource source, string tempFile, CancellationToken cancellationToken)
    {
        _logger.Info($"Downloading '{definition.DisplayName}' from {source.Url}");

        await using (var httpStream = await _httpClient.GetStreamAsync(source.Url, cancellationToken))
        await using (var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await httpStream.CopyToAsync(fileStream, cancellationToken);
        }

        var actualSha256 = await ComputeSha256Async(tempFile, cancellationToken);
        VerifyHash(definition, source, actualSha256);
    }

    private void VerifyHash(ToolDefinition definition, ToolSource source, string actualSha256)
    {
        if (source.ExpectedSha256 is not null)
        {
            if (!string.Equals(actualSha256, source.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"'{definition.DisplayName}' download from {source.Url} has SHA-256 {actualSha256}, " +
                    $"expected {source.ExpectedSha256}. Refusing to install a file that does not match.");
            }

            return;
        }

        // No pinned hash (e.g. steamcmd, which Valve updates in place) - the download is allowed,
        // but presenting it as verified would be a lie. Log the actual hash so it can be pinned later.
        _logger.Warning(
            $"'{definition.DisplayName}' has no pinned SHA-256 for {source.Url}, so this download was not " +
            $"verified against a known-good hash. Actual SHA-256: {actualSha256}.");
    }

    private static void InstallSingleFile(ToolDefinition definition, string tempFile, string versionDirectory)
    {
        Directory.CreateDirectory(versionDirectory);
        var destination = Path.Combine(versionDirectory, definition.RelativeExecutablePath);
        var destinationDirectory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        File.Move(tempFile, destination);
    }

    private static void InstallZip(
        ToolDefinition definition,
        ToolSource source,
        string tempFile,
        string tempExtractDirectory,
        string versionDirectory)
    {
        Directory.CreateDirectory(tempExtractDirectory);
        ExtractZipSafely(tempFile, tempExtractDirectory);

        var extractedExecutable = Path.Combine(tempExtractDirectory, definition.RelativeExecutablePath);
        if (!File.Exists(extractedExecutable))
        {
            throw new InvalidOperationException(
                $"'{definition.DisplayName}' archive from {source.Url} did not contain the expected " +
                $"executable at '{definition.RelativeExecutablePath}'.");
        }

        Directory.Move(tempExtractDirectory, versionDirectory);
    }

    /// <summary>
    /// Extracts a zip while rejecting any entry whose path would land outside <paramref name="destinationDirectory"/>
    /// (a "../" entry, or an absolute path baked into the entry name) - a zip is untrusted input until this passes.
    /// </summary>
    private static void ExtractZipSafely(string zipPath, string destinationDirectory)
    {
        var normalizedRoot = Path.GetFullPath(destinationDirectory) + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var entryPath = Path.GetFullPath(Path.Combine(destinationDirectory, entry.FullName));
            if (!entryPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Zip entry '{entry.FullName}' resolves outside the extraction directory. Refusing to " +
                    "extract this archive - it may be corrupted or malicious.");
            }

            // A directory entry has an empty Name (only FullName, ending in '/'); there is nothing to write.
            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(entryPath);
                continue;
            }

            var entryDirectory = Path.GetDirectoryName(entryPath);
            if (!string.IsNullOrEmpty(entryDirectory))
            {
                Directory.CreateDirectory(entryDirectory);
            }

            entry.ExtractToFile(entryPath, overwrite: true);
        }
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Cache key for a source, computable without downloading anything so a repeat call can skip the
    /// network entirely. Derived from the pinned hash when there is one (most specific), otherwise from
    /// the URL - accepting that an in-place vendor update (steamcmd) is invisible to the cache until it
    /// is cleared, which is the same trade-off <see cref="ToolSource.ExpectedSha256"/> already documents.
    /// </summary>
    private static string VersionTagFor(ToolSource source)
    {
        var seed = source.ExpectedSha256 ?? source.Url;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
