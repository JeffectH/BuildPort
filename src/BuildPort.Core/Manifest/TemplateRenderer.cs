using System.Globalization;
using System.Text;

namespace BuildPort.Core.Manifest;

/// <summary>
/// Substitutes <c>{name}</c> placeholders in manifest strings such as a zip's
/// <see cref="ArtifactDefinition.FileNameTemplate"/>. An unknown placeholder throws instead of
/// rendering an empty string, because a silently dropped placeholder produces a file named
/// "_0.9.10.zip" with no clue why the game name is missing.
/// </summary>
public sealed class TemplateRenderer
{
    private readonly Dictionary<string, string> _values;

    /// <param name="values">
    /// Placeholder name to value. A "date" entry is added automatically when the caller does not
    /// supply one, so every template can use <c>{date}</c> without extra wiring.
    /// </param>
    public TemplateRenderer(IReadOnlyDictionary<string, string>? values = null)
    {
        _values = values is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(values, StringComparer.Ordinal);

        _values.TryAdd("date", DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>Convenience factory for the common case: a target rendering with version/game/target.</summary>
    public static TemplateRenderer ForTarget(
        string version, string game, string target, IReadOnlyDictionary<string, string>? extraValues = null)
    {
        var values = extraValues is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(extraValues, StringComparer.Ordinal);

        values["version"] = version;
        values["game"] = game;
        values["target"] = target;

        return new TemplateRenderer(values);
    }

    /// <summary>
    /// Renders <paramref name="template"/>, replacing every <c>{name}</c> with its value.
    /// <c>{{</c> and <c>}}</c> are literal braces. Throws <see cref="FormatException"/> for an
    /// unknown placeholder or an unbalanced brace - both are authoring mistakes in the manifest,
    /// and a wrong file name is worse than a loud failure.
    /// </summary>
    public string Render(string template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var result = new StringBuilder(template.Length);
        var i = 0;

        while (i < template.Length)
        {
            var c = template[i];

            if (c == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    result.Append('{');
                    i += 2;
                    continue;
                }

                var close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    throw new FormatException(
                        $"Unclosed '{{' at position {i} in template \"{template}\". " +
                        "Close every placeholder with '}', and escape a literal brace as '{{' or '}}'.");
                }

                var name = template[(i + 1)..close];
                if (!_values.TryGetValue(name, out var value))
                {
                    var available = string.Join(", ", _values.Keys.OrderBy(k => k, StringComparer.Ordinal));
                    throw new FormatException(
                        $"Unknown placeholder '{{{name}}}' at position {i} in template \"{template}\". " +
                        $"Available placeholders: {available}.");
                }

                result.Append(value);
                i = close + 1;
                continue;
            }

            if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    result.Append('}');
                    i += 2;
                    continue;
                }

                throw new FormatException(
                    $"Unmatched '}}' at position {i} in template \"{template}\". Escape a literal '}}' as '}}}}'.");
            }

            result.Append(c);
            i++;
        }

        return result.ToString();
    }

    /// <summary>
    /// Replaces characters that are invalid in a file name on Windows (the strictest of the
    /// platforms BuildPort runs on) with '_'. Only call this on a value that becomes a file name -
    /// applying it elsewhere would silently rewrite unrelated text such as a remote path.
    /// </summary>
    public static string SanitizeFileName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            // Hardcoded rather than Path.GetInvalidFileNameChars(): that call is platform-dependent
            // (':' is valid on Linux), and a name sanitized on a Linux build agent must still be
            // safe once someone unzips the artifact on Windows.
            builder.Append(InvalidFileNameChars.Contains(ch) || char.IsControl(ch) ? '_' : ch);
        }

        return builder.ToString();
    }

    private static readonly char[] InvalidFileNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];
}
