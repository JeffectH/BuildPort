using System.Collections.Concurrent;

namespace BuildPort.Core.Diagnostics;

/// <summary>
/// Holds every secret value that passed through the process, so that no log line,
/// command echo or error message can carry one out. Vendor tools accept tokens as
/// command-line arguments, so the command text itself is a leak channel.
/// </summary>
public sealed class SecretRedactor
{
    public const string Placeholder = "[redacted]";

    private const int MinimumRedactableLength = 4;

    private readonly ConcurrentDictionary<string, byte> _values = new(StringComparer.Ordinal);

    /// <summary>Registers a value to strip from any text passing through <see cref="Redact"/>.</summary>
    public void Register(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < MinimumRedactableLength)
        {
            return;
        }

        _values.TryAdd(value, 0);
    }

    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var result = text;
        foreach (var secret in _values.Keys)
        {
            result = result.Replace(secret, Placeholder, StringComparison.Ordinal);
        }

        return result;
    }

    /// <summary>True when the text still contains a registered secret. Used to assert redaction in tests.</summary>
    public bool ContainsSecret(string? text)
        => !string.IsNullOrEmpty(text) && _values.Keys.Any(secret => text.Contains(secret, StringComparison.Ordinal));
}
