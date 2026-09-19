namespace BuildPort.Core.Manifest;

/// <summary>
/// Every problem found while loading and validating a manifest, gathered into one throw. Fixing a
/// release.yaml one error at a time, across five reruns, is exactly the friction this avoids.
/// </summary>
public sealed class ManifestValidationException : Exception
{
    /// <summary>Path to the manifest file, or the caller-supplied name for in-memory YAML.</summary>
    public string SourceName { get; }

    /// <summary>Every problem found, in the order they were discovered. Never empty.</summary>
    public IReadOnlyList<string> Errors { get; }

    public ManifestValidationException(string sourceName, IReadOnlyList<string> errors)
        : base(BuildMessage(sourceName, errors))
    {
        SourceName = sourceName;
        Errors = errors;
    }

    private static string BuildMessage(string sourceName, IReadOnlyList<string> errors)
    {
        if (errors.Count == 0)
        {
            // A caller that reaches for this exception has, by construction, already found a
            // problem - passing no errors means the caller itself has a bug worth surfacing here.
            throw new ArgumentException("ManifestValidationException requires at least one error.", nameof(errors));
        }

        return $"'{sourceName}' has {errors.Count} problem(s):\n" +
               string.Join('\n', errors.Select(e => $"  - {e}"));
    }
}
