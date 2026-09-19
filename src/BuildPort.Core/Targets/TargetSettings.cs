using System.Globalization;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;

namespace BuildPort.Core.Targets;

/// <summary>
/// Typed access to a target's free-form YAML settings.
/// YamlDotNet's typeless deserialization hands back every scalar as a string, so 'port: 22'
/// arrives as "22". Parsing lives here rather than in each of the six targets.
/// </summary>
public sealed class TargetSettings
{
    private readonly IReadOnlyDictionary<string, object?> _values;
    private readonly string _targetName;
    private readonly string _path;

    public TargetSettings(TargetDefinition definition)
        : this(definition.Settings, definition.Name, path: string.Empty)
    {
    }

    private TargetSettings(IReadOnlyDictionary<string, object?> values, string targetName, string path)
    {
        _values = values;
        _targetName = targetName;
        _path = path;
    }

    public bool Contains(string key) => _values.ContainsKey(key);

    /// <summary>Returns null when the key is absent. An empty scalar counts as absent.</summary>
    public string? GetStringOrDefault(string key)
    {
        if (!_values.TryGetValue(key, out var raw) || raw is null)
        {
            return null;
        }

        var text = raw as string ?? Convert.ToString(raw, CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    public string GetRequiredString(string key)
        => GetStringOrDefault(key) ?? throw Missing(key, "a non-empty value");

    public int GetInt32(string key, int defaultValue)
    {
        var text = GetStringOrDefault(key);
        if (text is null)
        {
            return defaultValue;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Invalid(key, text, "a whole number");
    }

    public bool GetBoolean(string key, bool defaultValue)
    {
        var text = GetStringOrDefault(key);
        if (text is null)
        {
            return defaultValue;
        }

        return bool.TryParse(text, out var value)
            ? value
            : throw Invalid(key, text, "true or false");
    }

    public IReadOnlyList<string> GetStringList(string key)
    {
        if (!_values.TryGetValue(key, out var raw) || raw is null)
        {
            return [];
        }

        if (raw is not List<object?> items)
        {
            throw Invalid(key, raw.ToString() ?? "?", "a list");
        }

        return [.. items.Select(item => item as string ?? Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty)];
    }

    /// <summary>Reads a nested mapping, e.g. the 'credentials:' block of a Steam target.</summary>
    public TargetSettings GetSection(string key)
    {
        if (!_values.TryGetValue(key, out var raw) || raw is null)
        {
            return new TargetSettings(
                new Dictionary<string, object?>(StringComparer.Ordinal), _targetName, Join(key));
        }

        return raw is Dictionary<string, object?> nested
            ? new TargetSettings(nested, _targetName, Join(key))
            : throw Invalid(key, raw.ToString() ?? "?", "a nested mapping");
    }

    /// <summary>
    /// Reads a secret pointer. The manifest never carries the value itself, so a bare token here
    /// is an authoring mistake and is rejected with the syntax the user should have written.
    /// </summary>
    public SecretRef GetRequiredSecretRef(string key)
    {
        var text = GetRequiredString(key);
        if (!SecretRef.TryParse(text, out var secretRef, out var error) || secretRef is null)
        {
            throw new InvalidOperationException($"Target '{_targetName}', setting '{Join(key)}': {error}");
        }

        return secretRef;
    }

    public SecretRef? GetSecretRefOrDefault(string key)
        => GetStringOrDefault(key) is null ? null : GetRequiredSecretRef(key);

    private string Join(string key) => _path.Length == 0 ? key : $"{_path}.{key}";

    private InvalidOperationException Missing(string key, string expectation)
        => new($"Target '{_targetName}' is missing setting '{Join(key)}'. Expected {expectation}.");

    private InvalidOperationException Invalid(string key, string actual, string expectation)
        => new($"Target '{_targetName}', setting '{Join(key)}': expected {expectation}, got '{actual}'.");
}
