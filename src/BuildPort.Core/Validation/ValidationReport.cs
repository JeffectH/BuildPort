namespace BuildPort.Core.Validation;

/// <summary>
/// Result of validating one artifact before it is handed to any target. Shaped like
/// <see cref="Targets.PreflightResult"/> on purpose: both answer "can this go out?" with the
/// same Errors/Warnings/Details/Succeeded vocabulary, so CLI and GUI can render either the
/// same way.
/// </summary>
public sealed record ValidationReport
{
    /// <summary>Blocking problems. Any error means the artifact must not be published.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Non-blocking problems, reported and then ignored.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Facts worth showing: detected exe name, file counts, sizes, computed hashes.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    public bool Succeeded => Errors.Count == 0;

    /// <summary>Combines several partial reports (one per rule group) into a single report.</summary>
    public static ValidationReport Merge(IEnumerable<ValidationReport> reports)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var details = new List<string>();

        foreach (var report in reports)
        {
            errors.AddRange(report.Errors);
            warnings.AddRange(report.Warnings);
            details.AddRange(report.Details);
        }

        return new ValidationReport { Errors = errors, Warnings = warnings, Details = details };
    }

    /// <summary>
    /// Renders a multi-line, human-readable report for CLI/GUI display. Errors and warnings are
    /// prefixed so they stand out from plain details, and errors are listed last so the most
    /// severe problems are the last thing the reader's eye lands on.
    /// </summary>
    public string Format()
    {
        var lines = new List<string> { Succeeded ? "Validation: OK" : "Validation: FAILED" };

        foreach (var detail in Details)
        {
            lines.Add($"  {detail}");
        }

        foreach (var warning in Warnings)
        {
            lines.Add($"  WARNING: {warning}");
        }

        foreach (var error in Errors)
        {
            lines.Add($"  ERROR: {error}");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
