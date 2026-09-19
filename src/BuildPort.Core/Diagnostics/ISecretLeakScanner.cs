namespace BuildPort.Core.Diagnostics;

/// <summary>One plaintext credential found sitting on disk.</summary>
public sealed record SecretLeakFinding
{
    public required string FilePath { get; init; }

    /// <summary>1-based line number, or null when the file is not line-oriented.</summary>
    public int? Line { get; init; }

    /// <summary>What was matched, e.g. "VK Play token" or "steamcmd session".</summary>
    public required string Description { get; init; }

    /// <summary>What the user should do about it. Never contains the secret itself.</summary>
    public required string Remediation { get; init; }
}

/// <summary>
/// Finds credentials lying around in the clear: vendor tools write tokens into their own INI and
/// log files, and BuildPort cannot stop them. Reporting where those files are is the next best thing.
/// </summary>
public interface ISecretLeakScanner
{
    Task<IReadOnlyList<SecretLeakFinding>> ScanAsync(string rootPath, CancellationToken cancellationToken);
}
