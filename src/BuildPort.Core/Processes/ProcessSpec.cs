namespace BuildPort.Core.Processes;

/// <summary>Everything needed to launch an external vendor tool.</summary>
public sealed record ProcessSpec
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>Vendor tools resolve their own DLLs relative to this, so it is never optional in practice.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Set when the tool prompts on stdin (steamcmd asking for a Steam Guard code).</summary>
    public bool RedirectStandardInput { get; init; }

    /// <summary>
    /// Written to stdin immediately after start, then stdin is closed. Used by tools that read a
    /// value from stdin rather than from an argument, which keeps the value out of the process list.
    /// </summary>
    public string? StandardInput { get; init; }

    public IReadOnlyDictionary<string, string> Environment { get; init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
