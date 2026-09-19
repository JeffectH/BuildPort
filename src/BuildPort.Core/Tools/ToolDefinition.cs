namespace BuildPort.Core.Tools;

/// <summary>How a downloaded tool source is packaged.</summary>
public enum ToolArchiveKind
{
    /// <summary>The URL points directly at the executable; nothing to unpack.</summary>
    None,

    Zip,

    TarGz,
}

/// <summary>
/// One OS-specific way to obtain a tool automatically.
/// </summary>
public sealed record ToolSource
{
    public required string Url { get; init; }

    public required ToolArchiveKind ArchiveKind { get; init; }

    /// <summary>
    /// Expected SHA-256 of the downloaded file, lowercase hex, or null when none is pinned.
    /// Some vendors (Valve's steamcmd) publish updates in place at a permanent URL, so a hash
    /// pinned here would go stale on the vendor's next release rather than ours. When set, a
    /// mismatch is a hard failure - the file is refused and deleted. When null, the download is
    /// allowed, but the actual hash of what was fetched must be surfaced as a warning so the
    /// user can choose to pin it; an unverified download must never be presented as safe.
    /// </summary>
    public string? ExpectedSha256 { get; init; }
}

/// <summary>
/// Describes an external vendor tool that BuildPort drives but does not ship. A tool is either
/// downloaded from one of its <see cref="Sources"/> or pointed at by a user-supplied path.
/// </summary>
public sealed record ToolDefinition
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>File name of the executable, with no path (e.g. "steamcmd.exe"). Used to validate a user-supplied path.</summary>
    public required string ExecutableFileName { get; init; }

    /// <summary>
    /// Path to the executable relative to the root of an extracted source (may include a subfolder;
    /// for a source with <see cref="ToolArchiveKind.None"/> this is the same as <see cref="ExecutableFileName"/>).
    /// </summary>
    public required string RelativeExecutablePath { get; init; }

    /// <summary>Download sources keyed by OS identifier ("windows", "linux", "osx"). Empty when none is known.</summary>
    public IReadOnlyDictionary<string, ToolSource> Sources { get; init; }
        = new Dictionary<string, ToolSource>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Shown when no automatic source applies (wrong OS, or none known) and no path override is configured.</summary>
    public required string ManualInstallHint { get; init; }
}
