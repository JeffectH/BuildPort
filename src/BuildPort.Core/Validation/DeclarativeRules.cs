using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BuildPort.Core.Manifest;

namespace BuildPort.Core.Validation;

/// <summary>
/// Runs the manifest's <c>validation.rules:</c> (<see cref="ValidationRuleDefinition"/>) against
/// one already-walked artifact: <c>forbidden</c> globs that must match nothing, <c>required</c>
/// globs that must match something, and an optional <c>file_hash</c> pin on one file.
/// </summary>
public static class DeclarativeRules
{
    private const int MaxListedPaths = 10;

    public static ValidationReport Validate(IReadOnlyList<ValidationRuleDefinition> rules, string artifactName, ArtifactFileTree tree)
    {
        var errors = new List<string>();
        var details = new List<string>();

        foreach (var rule in rules)
        {
            // Artifact names are dictionary keys elsewhere in the manifest (ArtifactResolver's
            // cache uses StringComparer.Ordinal) - match the same way here.
            if (rule.Artifact is not null && !string.Equals(rule.Artifact, artifactName, StringComparison.Ordinal))
            {
                continue;
            }

            ValidateForbidden(rule.Forbidden, artifactName, tree, errors, details);
            ValidateRequired(rule.Required, artifactName, tree, errors);

            if (rule.FileHash is { } fileHash)
            {
                ValidateFileHash(fileHash, artifactName, tree, errors, details);
            }
        }

        return new ValidationReport { Errors = errors, Details = details };
    }

    private static void ValidateForbidden(
        IReadOnlyList<string> patterns, string artifactName, ArtifactFileTree tree, List<string> errors, List<string> details)
    {
        foreach (var pattern in patterns)
        {
            var matches = tree.Files
                .Where(f => GlobMatcher.IsMatch(pattern, f.RelativePath))
                .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
                .Select(f => f.RelativePath)
                .ToList();

            if (matches.Count == 0)
            {
                continue;
            }

            errors.Add($"Forbidden pattern '{pattern}' matched {matches.Count} file(s) in artifact '{artifactName}'.");

            foreach (var match in matches.Take(MaxListedPaths))
            {
                details.Add($"Forbidden match ('{pattern}'): {match}");
            }

            var remaining = matches.Count - MaxListedPaths;
            if (remaining > 0)
            {
                details.Add($"...and {remaining} more");
            }
        }
    }

    private static void ValidateRequired(IReadOnlyList<string> patterns, string artifactName, ArtifactFileTree tree, List<string> errors)
    {
        foreach (var pattern in patterns)
        {
            var hasMatch = tree.Files.Any(f => GlobMatcher.IsMatch(pattern, f.RelativePath));
            if (!hasMatch)
            {
                errors.Add($"Required pattern '{pattern}' matched no files in artifact '{artifactName}'.");
            }
        }
    }

    private static void ValidateFileHash(
        FileHashRuleDefinition rule, string artifactName, ArtifactFileTree tree, List<string> errors, List<string> details)
    {
        var normalizedPath = rule.Path.Replace('\\', '/').TrimStart('/');
        var file = tree.Files.FirstOrDefault(f => string.Equals(f.RelativePath, normalizedPath, StringComparison.OrdinalIgnoreCase));

        if (file is null)
        {
            errors.Add($"File hash check failed: '{rule.Path}' does not exist in artifact '{artifactName}'.");
            return;
        }

        using var stream = File.OpenRead(file.AbsolutePath);
        var actualHash = Convert.ToHexString(SHA256.HashData(stream));

        if (rule.Sha256.Any(expected => string.Equals(expected, actualHash, StringComparison.OrdinalIgnoreCase)))
        {
            details.Add($"File hash OK: '{rule.Path}' ({actualHash}).");
            return;
        }

        // Surface the actual hash: if this mismatch is an expected SDK update rather than a
        // mistake, the user needs this exact value to pin it in the manifest.
        errors.Add(
            $"File hash mismatch for '{rule.Path}' in artifact '{artifactName}': actual SHA-256 is {actualHash}, " +
            "which is not in the manifest's expected list. If this is a known SDK update, pin this hash in the manifest.");
    }
}

/// <summary>
/// Minimal glob matcher for <c>forbidden</c>/<c>required</c> patterns: <c>*</c> (any run of
/// characters within one path segment), <c>?</c> (exactly one character within a segment), and
/// <c>**</c> (any run of characters across segments, including none - so <c>"**/*.pdb"</c>
/// matches both <c>"a.pdb"</c> at the root and <c>"sub/dir/a.pdb"</c>).
///
/// Written by hand because the repository does not already reference
/// Microsoft.Extensions.FileSystemGlobbing and adding a NuGet package for this is not
/// justified - matching is a single regex translation.
///
/// Matching is always case-insensitive and against forward-slash paths, matching
/// <see cref="ArtifactFileTree"/>'s <see cref="FileEntry.RelativePath"/> convention.
/// </summary>
public static class GlobMatcher
{
    public static bool IsMatch(string pattern, string candidatePath)
    {
        var normalizedPattern = pattern.Replace('\\', '/');
        var normalizedCandidate = candidatePath.Replace('\\', '/');
        var regex = BuildRegex(normalizedPattern);
        return regex.IsMatch(normalizedCandidate);
    }

    private static Regex BuildRegex(string pattern)
    {
        var sb = new StringBuilder("^");
        var i = 0;

        while (i < pattern.Length)
        {
            var c = pattern[i];

            if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                if (i + 2 < pattern.Length && pattern[i + 2] == '/')
                {
                    // "**/" - zero or more whole directory segments, so the pattern also matches
                    // at the root (no leading directory at all).
                    sb.Append("(?:.*/)?");
                    i += 3;
                }
                else
                {
                    // Trailing "**" (no following slash) - any run of characters, including "/".
                    sb.Append(".*");
                    i += 2;
                }

                continue;
            }

            if (c == '*')
            {
                sb.Append("[^/]*");
                i++;
                continue;
            }

            if (c == '?')
            {
                sb.Append("[^/]");
                i++;
                continue;
            }

            sb.Append(Regex.Escape(c.ToString()));
            i++;
        }

        sb.Append('$');
        return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
