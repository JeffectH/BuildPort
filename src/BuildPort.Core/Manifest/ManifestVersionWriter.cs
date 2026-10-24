using System.Text.RegularExpressions;

namespace BuildPort.Core.Manifest;

public static class ManifestVersionWriter
{
    private static readonly Regex VersionLine = new(
        @"^version:(?<gap>[ \t]*)(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s#]+))(?<rest>.*)$",
        RegexOptions.Compiled);

    public static string SetVersion(string manifestYaml, string newVersion)
    {
        ArgumentNullException.ThrowIfNull(manifestYaml);
        ArgumentException.ThrowIfNullOrWhiteSpace(newVersion);

        var lines = manifestYaml.Split('\n');
        var found = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var hasTrailingCr = line.EndsWith('\r');
            var body = hasTrailingCr ? line[..^1] : line;

            var match = VersionLine.Match(body);
            if (!match.Success)
            {
                continue;
            }

            var replacementValue = match.Groups["dq"].Success
                ? $"\"{newVersion}\""
                : match.Groups["sq"].Success
                    ? $"'{newVersion}'"
                    : newVersion;

            var newBody = $"version:{match.Groups["gap"].Value}{replacementValue}{match.Groups["rest"].Value}";
            lines[i] = hasTrailingCr ? newBody + "\r" : newBody;
            found = true;
            break;
        }

        if (!found)
        {
            throw new InvalidOperationException(
                "Manifest has no top-level 'version:' key to update. Add 'version: \"x.y.z\"' at the top level of the file.");
        }

        return string.Join('\n', lines);
    }

    public static async Task SetVersionInFileAsync(string manifestPath, string newVersion, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);

        var original = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
        var updated = SetVersion(original, newVersion);
        await File.WriteAllTextAsync(manifestPath, updated, cancellationToken).ConfigureAwait(false);
    }
}
