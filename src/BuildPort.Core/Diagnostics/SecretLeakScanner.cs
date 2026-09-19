using System.Text;
using System.Text.RegularExpressions;

namespace BuildPort.Core.Diagnostics;

/// <summary>
/// Walks a directory tree looking for credentials vendor tools left lying around in the clear
/// (see docs/vendor-tools.md). A finding never carries the secret value itself - only where it
/// is, on which line, and what kind of thing was matched - so running the scanner, or printing
/// its results, can never become a leak of its own.
/// </summary>
public sealed class SecretLeakScanner : ISecretLeakScanner
{
    // Config/log files worth reading are kilobytes to low megabytes. A build tree next to them
    // is routinely gigabytes; refusing anything past this bound keeps a scan from reading a
    // release artifact end to end just because its extension happened to be on the allow-list.
    private const long MaxScannableFileBytes = 20 * 1024 * 1024;

    private const int ProbeBytes = 4096;

    // Guards against runaway recursion on a pathological or cyclic tree. Ordinary build output
    // never nests this deep.
    private const int MaxDirectoryDepth = 64;

    // Only files with one of these extensions are opened at all. Everything else - textures,
    // binaries, the build payload itself - is skipped by name before a single byte is read.
    private static readonly HashSet<string> CandidateExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ini", ".log", ".txt", ".cfg", ".conf", ".config", ".json", ".xml", ".yml", ".yaml",
        ".vdf", ".env", ".pem", ".key", ".crt", ".settings",
    };

    private static readonly Regex BuildIniKeyPattern = new(
        @"^\s*(Token|UserName|OldEncryptKeys)\s*=\s*(\S.*)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex PrivateKeyHeaderPattern = new(
        @"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex HexSecretAssignmentPattern = new(
        @"\b(token|secret|password|passwd|pwd|api[_-]?key|access[_-]?key|client[_-]?secret)\b\s*[:=]\s*[""']?[0-9a-fA-F]{32,}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // A handful of well-known token shapes: GitHub, Slack, AWS, Google API keys, Stripe, JWTs.
    private static readonly Regex KnownTokenPrefixPattern = new(
        @"(gh[pousr]_[A-Za-z0-9]{20,})" +
        @"|(xox[baprs]-[A-Za-z0-9-]{10,})" +
        @"|(AKIA[0-9A-Z]{16})" +
        @"|(AIza[0-9A-Za-z\-_]{35})" +
        @"|(sk_(live|test)_[0-9a-zA-Z]{10,})" +
        @"|(eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly IBuildPortLogger _logger;

    public SecretLeakScanner(IBuildPortLogger logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<SecretLeakFinding>> ScanAsync(string rootPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        cancellationToken.ThrowIfCancellationRequested();

        if (!Directory.Exists(rootPath))
        {
            _logger.Warning($"Secret leak scan: '{rootPath}' does not exist or is not a directory. Nothing was scanned.");
            return [];
        }

        var findings = new List<SecretLeakFinding>();
        var skipped = new List<string>();

        await WalkAsync(rootPath, depth: 0, findings, skipped, cancellationToken).ConfigureAwait(false);

        if (skipped.Count > 0)
        {
            _logger.Warning(
                $"Secret leak scan: {skipped.Count} path(s) under '{rootPath}' could not be scanned. " +
                "Enable verbose logging to see which ones.");
        }

        return findings;
    }

    private async Task WalkAsync(
        string directory, int depth, List<SecretLeakFinding> findings, List<string> skipped, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (depth > MaxDirectoryDepth)
        {
            Skip(skipped, directory, $"nesting exceeds the {MaxDirectoryDepth}-level scan limit");
            return;
        }

        string[] entries;
        try
        {
            // Materializing inside the try captures errors from the enumeration itself, not just
            // from opening the directory handle.
            entries = Directory.EnumerateFileSystemEntries(directory).ToArray();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Skip(skipped, directory, $"{ex.GetType().Name}: {ex.Message}");
            return;
        }

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(entry);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                Skip(skipped, entry, $"{ex.GetType().Name}: {ex.Message}");
                continue;
            }

            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                // Never follow a symlink or junction: it can cycle back into the tree, and a
                // legitimate build has no reason to link outside itself.
                continue;
            }

            if (attributes.HasFlag(FileAttributes.Directory))
            {
                await WalkAsync(entry, depth + 1, findings, skipped, cancellationToken).ConfigureAwait(false);
                continue;
            }

            await ScanFileAsync(entry, findings, skipped, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ScanFileAsync(
        string filePath, List<SecretLeakFinding> findings, List<string> skipped, CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(filePath);
        if (!CandidateExtensions.Contains(Path.GetExtension(fileName)))
        {
            return;
        }

        long lengthBytes;
        try
        {
            lengthBytes = new FileInfo(filePath).Length;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Skip(skipped, filePath, $"{ex.GetType().Name}: {ex.Message}");
            return;
        }

        if (lengthBytes == 0)
        {
            return;
        }

        if (lengthBytes > MaxScannableFileBytes)
        {
            Skip(skipped, filePath, $"too large to scan ({lengthBytes} bytes)");
            return;
        }

        string? content;
        try
        {
            content = await TryReadAsTextAsync(filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Skip(skipped, filePath, $"could not read: {ex.GetType().Name}: {ex.Message}");
            return;
        }

        if (content is null)
        {
            Skip(skipped, filePath, "looks binary");
            return;
        }

        if (IsSteamConfigVdf(filePath, fileName))
        {
            findings.Add(new SecretLeakFinding
            {
                FilePath = filePath,
                Line = null,
                Description = "steamcmd saved login session (config.vdf).",
                Remediation = "This file holds a live steamcmd login session for this machine. Treat it as a " +
                    "credential: never copy, share, back up publicly, or commit it.",
            });
        }

        if (string.Equals(fileName, "build.ini", StringComparison.OrdinalIgnoreCase))
        {
            ScanBuildIni(filePath, content, findings);
        }

        if (fileName.EndsWith(".settings.json", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new SecretLeakFinding
            {
                FilePath = filePath,
                Line = null,
                Description = "Possible cached uploader credentials (*.settings.json).",
                Remediation = "Vendor uploader tools sometimes cache tokens here between runs. Verify this file " +
                    "holds no plaintext secret before sharing, backing up, or committing it.",
            });
        }

        if (fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
        {
            ScanLogFile(filePath, content, findings);
        }

        ScanGenericHeuristics(filePath, content, findings);
    }

    private static void ScanBuildIni(string filePath, string content, List<SecretLeakFinding> findings)
    {
        var lines = SplitLines(content);
        for (var i = 0; i < lines.Length; i++)
        {
            var match = BuildIniKeyPattern.Match(lines[i]);
            if (!match.Success || !match.Groups[2].Success || match.Groups[2].Value.Trim().Length == 0)
            {
                continue;
            }

            var (description, remediation) = DescribeBuildIniKey(match.Groups[1].Value);
            findings.Add(new SecretLeakFinding
            {
                FilePath = filePath,
                Line = i + 1,
                Description = description,
                Remediation = remediation,
            });
        }
    }

    private static (string Description, string Remediation) DescribeBuildIniKey(string key)
    {
        if (string.Equals(key, "Token", StringComparison.OrdinalIgnoreCase))
        {
            return (
                "VK Play build.ini: 'Token=' set in plaintext.",
                "bstool.exe reads its upload token from this line. Rotate the token if this file was ever " +
                "shared or backed up, and keep it out of version control.");
        }

        if (string.Equals(key, "UserName", StringComparison.OrdinalIgnoreCase))
        {
            return (
                "VK Play build.ini: 'UserName=' set in plaintext.",
                "This identifies the VK Play account this build.ini uploads to. Treat the file as sensitive and " +
                "keep it out of version control and shared drives.");
        }

        return (
            "VK Play build.ini: 'OldEncryptKeys=' set in plaintext.",
            "This holds legacy encryption key material for the VK Play uploader. Treat the file as sensitive " +
            "and keep it out of version control and shared drives.");
    }

    private static void ScanLogFile(string filePath, string content, List<SecretLeakFinding> findings)
    {
        var lines = SplitLines(content);
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains("-token=", StringComparison.Ordinal))
            {
                continue;
            }

            findings.Add(new SecretLeakFinding
            {
                FilePath = filePath,
                Line = i + 1,
                Description = "VK Play log: '-token=' command-line argument recorded in plaintext.",
                Remediation = "bstool.exe writes its full command line, including the token argument, into this " +
                    "log on every run. BuildPort cannot stop the vendor tool from writing it - rotate the token " +
                    "and restrict access to this log file.",
            });
        }
    }

    private static void ScanGenericHeuristics(string filePath, string content, List<SecretLeakFinding> findings)
    {
        var lines = SplitLines(content);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            if (PrivateKeyHeaderPattern.IsMatch(line))
            {
                findings.Add(new SecretLeakFinding
                {
                    FilePath = filePath,
                    Line = i + 1,
                    Description = "Private key block (PEM header) found in plaintext.",
                    Remediation = "A PEM private key was found on disk. Rotate the key if this file was ever " +
                        "shared or backed up, and keep private keys out of build output and version control.",
                });
            }

            if (HexSecretAssignmentPattern.IsMatch(line))
            {
                findings.Add(new SecretLeakFinding
                {
                    FilePath = filePath,
                    Line = i + 1,
                    Description = "Credential-looking field assigned a long hex value.",
                    Remediation = "A field named like a token, secret, password or key is set to a long hex " +
                        "string in plaintext. Move it into BuildPort's secret store instead of leaving it here.",
                });
            }

            if (KnownTokenPrefixPattern.IsMatch(line))
            {
                findings.Add(new SecretLeakFinding
                {
                    FilePath = filePath,
                    Line = i + 1,
                    Description = "String matches a known API token format.",
                    Remediation = "A value on this line matches a well-known API token prefix. Rotate it and " +
                        "move it into BuildPort's secret store instead of leaving it here.",
                });
            }
        }
    }

    private static bool IsSteamConfigVdf(string filePath, string fileName)
    {
        if (!string.Equals(fileName, "config.vdf", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parentDirectoryName = Path.GetFileName(Path.GetDirectoryName(filePath));
        return string.Equals(parentDirectoryName, "config", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] SplitLines(string content)
        => content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static void Skip(List<string> skipped, string path, string reason)
        => skipped.Add($"{path} ({reason})");

    /// <summary>
    /// Reads a file as text, or returns null when it looks binary. Encoding is picked from a BOM
    /// when one is present - build.ini from the VK Play tool is UTF-16 with one - and falls back
    /// to UTF-8 otherwise. A NUL byte in the first few KB with no recognized BOM is treated as a
    /// binary file rather than guessed at, since decoding it as text would just hand garbage to
    /// the regexes below.
    /// </summary>
    private static async Task<string?> TryReadAsTextAsync(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        var probeLength = (int)Math.Min(ProbeBytes, stream.Length);
        var probe = new byte[probeLength];
        var readBytes = await stream.ReadAsync(probe.AsMemory(0, probeLength), cancellationToken).ConfigureAwait(false);

        var (encoding, bomLength) = DetectEncoding(probe.AsSpan(0, readBytes));
        if (encoding is null)
        {
            return null;
        }

        stream.Position = bomLength;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    private static (Encoding? Encoding, int BomLength) DetectEncoding(ReadOnlySpan<byte> probe)
    {
        if (probe.Length >= 4 && probe[0] == 0xFF && probe[1] == 0xFE && probe[2] == 0x00 && probe[3] == 0x00)
        {
            return (new UTF32Encoding(bigEndian: false, byteOrderMark: false), 4);
        }

        if (probe.Length >= 4 && probe[0] == 0x00 && probe[1] == 0x00 && probe[2] == 0xFE && probe[3] == 0xFF)
        {
            return (new UTF32Encoding(bigEndian: true, byteOrderMark: false), 4);
        }

        if (probe.Length >= 3 && probe[0] == 0xEF && probe[1] == 0xBB && probe[2] == 0xBF)
        {
            return (new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 3);
        }

        if (probe.Length >= 2 && probe[0] == 0xFF && probe[1] == 0xFE)
        {
            return (new UnicodeEncoding(bigEndian: false, byteOrderMark: false), 2);
        }

        if (probe.Length >= 2 && probe[0] == 0xFE && probe[1] == 0xFF)
        {
            return (new UnicodeEncoding(bigEndian: true, byteOrderMark: false), 2);
        }

        // No BOM: a NUL byte this early almost never occurs in genuine UTF-8/ASCII text written
        // by a config or log writer - assume binary rather than decode it into garbage.
        if (probe.IndexOf((byte)0) >= 0)
        {
            return (null, 0);
        }

        return (new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 0);
    }
}
