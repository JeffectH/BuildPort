using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Targets;

namespace BuildPort.Core.Pipeline;

/// <summary>
/// The outcome of one full pipeline run: what shipped, what didn't, and why. Saved to disk so
/// <c>--retry-failed</c> (see <see cref="RetrySelector"/>) can read back exactly which targets to
/// run again, and so CI can parse a release without scraping terminal output.
/// </summary>
public sealed record ReleaseReport
{
    /// <summary>
    /// Current shape of this JSON document. A future BuildPort version checks this before trusting
    /// anything else in the file, so it can refuse - or migrate - a report from a version it does
    /// not understand instead of guessing at renamed or reshaped fields.
    /// </summary>
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public required string Version { get; init; }

    public required string Game { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required TimeSpan Duration { get; init; }

    public required IReadOnlyList<TargetResult> Targets { get; init; }

    /// <summary>
    /// True when preflight blocked the release and nothing was ever uploaded. Distinct from
    /// "every target ran and failed": callers (CI in particular) need to tell a configuration
    /// problem apart from a publishing problem, and a state this important must not be recovered
    /// by matching on the text of a message.
    /// </summary>
    public bool BlockedByPreflight { get; init; }

    /// <summary>True only when every target in the run succeeded.</summary>
    public bool FullySucceeded => Targets.Count > 0 && Targets.All(t => t.Status == TargetStatus.Succeeded);

    /// <summary>
    /// True when the run is neither a clean success nor a clean failure - some targets shipped,
    /// some did not. Rule #3: this must never be hidden behind a flat "release failed"; the
    /// terminal table in <see cref="ToTable"/> always shows it explicitly.
    /// </summary>
    public bool IsPartial => !FullySucceeded && Targets.Any(t => t.Status == TargetStatus.Succeeded);

    public bool HasFailures => Targets.Any(t => t.Status == TargetStatus.Failed);

    /// <summary>Non-zero when any target failed - what a CLI's Main should return.</summary>
    public int ExitCode => HasFailures ? 1 : 0;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Builds a report from one run's raw results, redacting every target's message and public URL
    /// through <paramref name="redactor"/> first. The report is what gets written to disk and read
    /// by the next process, so nothing that ever touched <paramref name="redactor"/> - a token
    /// echoed into a vendor tool's error output, for instance - may reach it unredacted.
    /// </summary>
    public static ReleaseReport FromRun(
        ReleaseManifest manifest,
        DateTimeOffset startedAt,
        TimeSpan duration,
        IReadOnlyList<TargetResult> targets,
        SecretRedactor redactor,
        bool blockedByPreflight = false)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(redactor);

        var redacted = targets
            .Select(t => t with
            {
                Message = t.Message is null ? null : redactor.Redact(t.Message),
                PublicUrl = t.PublicUrl is null ? null : redactor.Redact(t.PublicUrl),
            })
            .ToList();

        return new ReleaseReport
        {
            BlockedByPreflight = blockedByPreflight,
            Version = manifest.Version,
            Game = manifest.Game,
            StartedAt = startedAt,
            Duration = duration,
            Targets = redacted,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static ReleaseReport FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        ReleaseReport? report;
        try
        {
            report = JsonSerializer.Deserialize<ReleaseReport>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Could not parse release report JSON: {ex.Message}", ex);
        }

        if (report is null)
        {
            throw new FormatException("Release report JSON deserialized to nothing (the document was 'null').");
        }

        if (report.FormatVersion != CurrentFormatVersion)
        {
            throw new FormatException(
                $"This release report has format version {report.FormatVersion}, but this build of " +
                $"BuildPort understands version {CurrentFormatVersion}. Re-run the release with a " +
                "matching BuildPort version, or upgrade BuildPort to read this report.");
        }

        return report;
    }

    public static ReleaseReport LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Release report not found at '{path}'.", path);
        }

        return FromJson(File.ReadAllText(path));
    }

    public Task SaveToFileAsync(string path, CancellationToken cancellationToken)
        => File.WriteAllTextAsync(path, ToJson(), cancellationToken);

    /// <summary>Fixed-width table for the terminal: target, status, duration, message, URL.</summary>
    public string ToTable()
    {
        string[] headers = ["TARGET", "STATUS", "DURATION", "MESSAGE", "URL"];

        var rows = Targets
            .Select(t => new[]
            {
                t.TargetName,
                t.Status.ToString(),
                FormatDuration(t.Duration),
                t.Message ?? string.Empty,
                t.PublicUrl ?? string.Empty,
            })
            .ToList();

        var allRows = new List<string[]> { headers };
        allRows.AddRange(rows);

        var widths = new int[headers.Length];
        foreach (var row in allRows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                widths[i] = Math.Max(widths[i], row[i].Length);
            }
        }

        var builder = new StringBuilder();
        foreach (var row in allRows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                var isLastColumn = i == row.Length - 1;
                builder.Append(isLastColumn ? row[i] : row[i].PadRight(widths[i] + 2));
            }

            builder.Append('\n');
        }

        builder.Append('\n').Append(BuildSummaryLine());
        return builder.ToString();
    }

    private string BuildSummaryLine()
    {
        if (FullySucceeded)
        {
            return $"All {Targets.Count} target(s) succeeded.";
        }

        var succeeded = Targets.Count(t => t.Status == TargetStatus.Succeeded);
        var failed = Targets.Count(t => t.Status == TargetStatus.Failed);
        var skipped = Targets.Count(t => t.Status == TargetStatus.Skipped);

        return IsPartial
            ? $"PARTIAL RELEASE: {succeeded} succeeded, {failed} failed, {skipped} skipped. " +
              "Targets that succeeded already shipped and cannot be rolled back."
            : $"RELEASE FAILED: {failed} failed, {skipped} skipped, none succeeded.";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalSeconds < 1)
        {
            return $"{duration.TotalMilliseconds:0}ms";
        }

        if (duration.TotalMinutes < 1)
        {
            return $"{duration.TotalSeconds:0.#}s";
        }

        return $"{(int)duration.TotalMinutes}m{duration.Seconds}s";
    }
}
