namespace BuildPort.Core.Manifest;

/// <summary>A declarative rule from <c>validation.rules:</c>.</summary>
public sealed record ValidationRuleDefinition
{
    /// <summary>Artifact this rule applies to. Null means every artifact.</summary>
    public string? Artifact { get; init; }

    /// <summary>Glob patterns that must not match anything inside the artifact.</summary>
    public IReadOnlyList<string> Forbidden { get; init; } = [];

    /// <summary>Glob patterns that must each match at least one entry.</summary>
    public IReadOnlyList<string> Required { get; init; } = [];

    /// <summary>Optional SHA-256 check for one file inside the artifact.</summary>
    public FileHashRuleDefinition? FileHash { get; init; }
}

/// <summary>
/// Pins a vendor SDK file to a known build. Platform SDKs ship look-alike DLLs
/// (a Debug and a Release steam_api64.dll), and shipping the wrong one is silent breakage.
/// </summary>
public sealed record FileHashRuleDefinition
{
    /// <summary>Path relative to the artifact root.</summary>
    public required string Path { get; init; }

    /// <summary>Accepted SHA-256 values, uppercase hex. Any match passes.</summary>
    public required IReadOnlyList<string> Sha256 { get; init; }
}

public sealed record ValidationDefinition
{
    /// <summary>Runs the built-in Unity build checks. On by default.</summary>
    public bool UnityDefaults { get; init; } = true;

    public IReadOnlyList<ValidationRuleDefinition> Rules { get; init; } = [];
}
