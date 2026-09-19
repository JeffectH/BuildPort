using System.Globalization;
using BuildPort.Core.Secrets;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace BuildPort.Core.Manifest;

/// <summary>
/// Loads a <see cref="ReleaseManifest"/> from YAML and validates it. Parsing goes through a
/// loosely-typed tree first (not straight into the manifest records) so that every problem in the
/// file can be collected before anything is thrown - see <see cref="ManifestValidationException"/>.
/// </summary>
public static class ManifestLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .Build();

    private static readonly string[] TopLevelKeys = ["version", "game", "description", "artifacts", "validation", "targets"];

    // Known raw-secret shapes: provider-specific token prefixes, plus a PEM key header. Checked
    // before the generic hex-string heuristic so a real prefix always gets its specific match.
    private static readonly string[] SecretPrefixes =
    [
        "ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", // GitHub tokens
        "AIza", // Google API key
        "sk-", // OpenAI-style API key
        "xox", // Slack tokens
        "-----BEGIN", // PEM private key block
    ];

    public static ReleaseManifest LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Manifest file not found at '{path}'. Check the path passed to BuildPort.", path);
        }

        return LoadFromText(File.ReadAllText(path), path);
    }

    public static ReleaseManifest LoadFromText(string yaml, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);

        object? normalizedRoot;
        try
        {
            normalizedRoot = Normalize(Deserializer.Deserialize<object?>(yaml));
        }
        catch (YamlException ex)
        {
            throw new ManifestValidationException(sourceName, [$"YAML syntax error: {ex.Message}"]);
        }

        if (normalizedRoot is not Dictionary<string, object?> root)
        {
            throw new ManifestValidationException(
                sourceName,
                [$"'{sourceName}' must contain a YAML mapping at the top level, e.g. start with 'version: 1.0.0'."]);
        }

        var errors = new List<string>();

        foreach (var key in root.Keys)
        {
            if (!TopLevelKeys.Contains(key, StringComparer.Ordinal))
            {
                errors.Add(
                    $"Unknown top-level key '{key}' in '{sourceName}'. " +
                    $"Valid keys are: {string.Join(", ", TopLevelKeys)}.");
            }
        }

        TryGetRequiredString(root, "version", $"'{sourceName}'", errors, out var version);
        TryGetRequiredString(root, "game", $"'{sourceName}'", errors, out var game);
        var description = TryGetOptionalString(root, "description") ?? string.Empty;

        errors.AddRange(FindRawSecrets(version, $"'{sourceName}'", "version"));
        errors.AddRange(FindRawSecrets(game, $"'{sourceName}'", "game"));
        errors.AddRange(FindRawSecrets(description, $"'{sourceName}'", "description"));

        root.TryGetValue("artifacts", out var rawArtifacts);
        var artifacts = ParseArtifacts(rawArtifacts, errors);
        ValidateArtifactReferences(artifacts, errors);

        foreach (var artifact in artifacts.Values)
        {
            var context = $"artifact '{artifact.Name}'";
            errors.AddRange(FindRawSecrets(artifact.Path, context, "path"));
            errors.AddRange(FindRawSecrets(artifact.From, context, "from"));
            errors.AddRange(FindRawSecrets(artifact.FileNameTemplate, context, "file_name_template"));
        }

        root.TryGetValue("validation", out var rawValidation);
        var validation = ParseValidation(rawValidation, artifacts, errors);

        root.TryGetValue("targets", out var rawTargets);
        var targets = ParseTargets(rawTargets, artifacts, errors);

        if (errors.Count > 0)
        {
            throw new ManifestValidationException(sourceName, errors);
        }

        return new ReleaseManifest
        {
            Version = version,
            Game = game,
            Description = description,
            Artifacts = artifacts,
            Validation = validation,
            Targets = targets,
        };
    }

    /// <summary>
    /// Converts YamlDotNet's typeless output (untyped dictionaries/lists keyed by <see cref="object"/>)
    /// into <see cref="Dictionary{TKey,TValue}"/> keyed by <see cref="string"/>, recursively. This is
    /// the shape every parsing helper below and <see cref="TargetDefinition.Settings"/> expects.
    /// </summary>
    private static object? Normalize(object? raw) => raw switch
    {
        null => null,
        IDictionary<object, object> map => map.ToDictionary(
            entry => Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty,
            entry => Normalize(entry.Value),
            StringComparer.Ordinal),
        IEnumerable<object> list => list.Select(Normalize).ToList(),
        _ => raw,
    };

    private static Dictionary<string, ArtifactDefinition> ParseArtifacts(object? rawArtifacts, List<string> errors)
    {
        var result = new Dictionary<string, ArtifactDefinition>(StringComparer.Ordinal);

        if (rawArtifacts is not Dictionary<string, object?> map || map.Count == 0)
        {
            errors.Add("'artifacts' must be a non-empty mapping of artifact name to its definition.");
            return result;
        }

        foreach (var (name, rawDefinition) in map)
        {
            if (rawDefinition is not Dictionary<string, object?> definition)
            {
                errors.Add($"Artifact '{name}' must be a mapping with at least a 'type' key.");
                continue;
            }

            if (!TryGetRequiredString(definition, "type", $"Artifact '{name}'", errors, out var typeText))
            {
                continue;
            }

            var kind = ParseArtifactKind(typeText);
            if (kind is null)
            {
                errors.Add($"Artifact '{name}' has unknown type '{typeText}'. Valid types: directory, file, zip.");
                continue;
            }

            var path = TryGetOptionalString(definition, "path");
            var from = TryGetOptionalString(definition, "from");
            var fileNameTemplate = TryGetOptionalString(definition, "file_name_template");

            switch (kind)
            {
                case ArtifactKind.Directory or ArtifactKind.File:
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        errors.Add($"Artifact '{name}' is a {kind.Value.ToString().ToLowerInvariant()} artifact and requires a non-empty 'path'.");
                    }

                    if (!string.IsNullOrWhiteSpace(from))
                    {
                        errors.Add($"Artifact '{name}' is a {kind.Value.ToString().ToLowerInvariant()} artifact and must not have 'from' (only a zip artifact derives from another).");
                    }

                    break;

                case ArtifactKind.Zip:
                    if (string.IsNullOrWhiteSpace(from))
                    {
                        errors.Add($"Artifact '{name}' is a zip artifact and requires a non-empty 'from' naming the source artifact.");
                    }

                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        errors.Add($"Artifact '{name}' is a zip artifact and must not have 'path' (set 'from' instead).");
                    }

                    break;
            }

            result[name] = new ArtifactDefinition
            {
                Name = name,
                Kind = kind.Value,
                Path = path,
                From = from,
                FileNameTemplate = fileNameTemplate,
            };
        }

        return result;
    }

    private static ArtifactKind? ParseArtifactKind(string typeText) => typeText.ToLowerInvariant() switch
    {
        "directory" => ArtifactKind.Directory,
        "file" => ArtifactKind.File,
        "zip" => ArtifactKind.Zip,
        _ => null,
    };

    /// <summary>
    /// Checks 'from' references once every artifact has been parsed, so forward references (a zip
    /// listed before the artifact it packages) work regardless of YAML key order.
    /// </summary>
    private static void ValidateArtifactReferences(
        Dictionary<string, ArtifactDefinition> artifacts, List<string> errors)
    {
        foreach (var artifact in artifacts.Values)
        {
            if (artifact.Kind != ArtifactKind.Zip || artifact.From is null)
            {
                continue; // missing 'from' on a zip is already reported by ParseArtifacts
            }

            if (artifact.From == artifact.Name)
            {
                errors.Add($"Artifact '{artifact.Name}' has 'from: {artifact.From}', which references itself.");
                continue;
            }

            if (!artifacts.TryGetValue(artifact.From, out var source))
            {
                errors.Add($"Artifact '{artifact.Name}' has 'from: {artifact.From}', which does not exist in 'artifacts'.");
                continue;
            }

            if (source.Kind == ArtifactKind.Zip)
            {
                errors.Add(
                    $"Artifact '{artifact.Name}' has 'from: {artifact.From}', but '{artifact.From}' is itself a zip. " +
                    "Zipping a zip is not supported - point 'from' at the original directory or file artifact.");
            }
        }
    }

    private static ValidationDefinition ParseValidation(
        object? raw, Dictionary<string, ArtifactDefinition> artifacts, List<string> errors)
    {
        if (raw is null)
        {
            return new ValidationDefinition();
        }

        if (raw is not Dictionary<string, object?> map)
        {
            errors.Add("'validation' must be a mapping.");
            return new ValidationDefinition();
        }

        var unityDefaults = true;
        if (map.TryGetValue("unity_defaults", out var rawUnityDefaults) && rawUnityDefaults is not null)
        {
            // YamlDotNet's typeless deserialization keeps plain scalars as strings rather than
            // sniffing "true"/"false" into bool, so parse leniently instead of pattern-matching bool.
            if (ScalarToString(rawUnityDefaults) is { } text && bool.TryParse(text, out var parsed))
            {
                unityDefaults = parsed;
            }
            else
            {
                errors.Add("'validation.unity_defaults' must be true or false.");
            }
        }

        var rules = new List<ValidationRuleDefinition>();
        if (map.TryGetValue("rules", out var rawRules) && rawRules is not null)
        {
            if (rawRules is not List<object?> ruleList)
            {
                errors.Add("'validation.rules' must be a list.");
            }
            else
            {
                for (var i = 0; i < ruleList.Count; i++)
                {
                    var rule = ParseValidationRule(ruleList[i], i, artifacts, errors);
                    if (rule is not null)
                    {
                        rules.Add(rule);
                    }
                }
            }
        }

        return new ValidationDefinition { UnityDefaults = unityDefaults, Rules = rules };
    }

    private static ValidationRuleDefinition? ParseValidationRule(
        object? raw, int index, Dictionary<string, ArtifactDefinition> artifacts, List<string> errors)
    {
        if (raw is not Dictionary<string, object?> map)
        {
            errors.Add($"'validation.rules[{index}]' must be a mapping.");
            return null;
        }

        var artifactName = TryGetOptionalString(map, "artifact");
        if (artifactName is not null && !artifacts.ContainsKey(artifactName))
        {
            errors.Add($"'validation.rules[{index}]' has 'artifact: {artifactName}', which does not exist in 'artifacts'.");
        }

        var forbidden = TryGetStringList(map, "forbidden", $"validation.rules[{index}].forbidden", errors);
        var required = TryGetStringList(map, "required", $"validation.rules[{index}].required", errors);

        FileHashRuleDefinition? fileHash = null;
        if (map.TryGetValue("file_hash", out var rawFileHash) && rawFileHash is not null)
        {
            fileHash = ParseFileHash(rawFileHash, index, errors);
        }

        return new ValidationRuleDefinition
        {
            Artifact = artifactName,
            Forbidden = forbidden,
            Required = required,
            FileHash = fileHash,
        };
    }

    private static FileHashRuleDefinition? ParseFileHash(object? raw, int ruleIndex, List<string> errors)
    {
        var fieldPath = $"validation.rules[{ruleIndex}].file_hash";

        if (raw is not Dictionary<string, object?> map)
        {
            errors.Add($"'{fieldPath}' must be a mapping.");
            return null;
        }

        if (!TryGetRequiredString(map, "path", $"'{fieldPath}'", errors, out var path))
        {
            return null;
        }

        if (!map.TryGetValue("sha256", out var rawSha) || rawSha is not List<object?> shaList || shaList.Count == 0)
        {
            errors.Add($"'{fieldPath}.sha256' must be a non-empty list of SHA-256 hex strings.");
            return null;
        }

        var hashes = new List<string>(shaList.Count);
        foreach (var item in shaList)
        {
            if (item is string text && IsSha256Hex(text))
            {
                hashes.Add(text.ToUpperInvariant());
            }
            else
            {
                errors.Add($"'{fieldPath}.sha256' has '{item}', which is not a 64-character hex SHA-256 value.");
            }
        }

        if (hashes.Count == 0)
        {
            return null; // every entry was already reported above
        }

        return new FileHashRuleDefinition { Path = path, Sha256 = hashes };
    }

    private static bool IsSha256Hex(string text) => text.Length == 64 && text.All(Uri.IsHexDigit);

    private static List<TargetDefinition> ParseTargets(
        object? rawTargets, Dictionary<string, ArtifactDefinition> artifacts, List<string> errors)
    {
        var result = new List<TargetDefinition>();

        if (rawTargets is not List<object?> list || list.Count == 0)
        {
            errors.Add("'targets' must be a non-empty list of target definitions.");
            return result;
        }

        var seenNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rawTarget in list)
        {
            if (rawTarget is not Dictionary<string, object?> map)
            {
                errors.Add("Every entry under 'targets' must be a mapping with at least a 'type' key.");
                continue;
            }

            if (!TryGetRequiredString(map, "type", "A target", errors, out var type))
            {
                continue;
            }

            var explicitName = TryGetOptionalString(map, "name");
            var effectiveName = string.IsNullOrWhiteSpace(explicitName) ? type : explicitName;

            if (!seenNames.Add(effectiveName))
            {
                errors.Add(
                    $"Two or more targets end up named '{effectiveName}'. " +
                    $"Add an explicit 'name' to each '{type}' target to tell them apart.");
            }

            var artifactName = TryGetOptionalString(map, "artifact");
            if (artifactName is not null && !artifacts.ContainsKey(artifactName))
            {
                errors.Add($"Target '{effectiveName}' has 'artifact: {artifactName}', which does not exist in 'artifacts'.");
            }

            var settings = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var (key, value) in map)
            {
                if (key is "type" or "name" or "artifact")
                {
                    continue;
                }

                settings[key] = value;
            }

            errors.AddRange(FindRawSecrets(settings, $"target '{effectiveName}'", "settings"));

            result.Add(new TargetDefinition
            {
                Type = type,
                Name = effectiveName,
                Artifact = artifactName,
                Settings = settings,
            });
        }

        return result;
    }

    private static bool TryGetRequiredString(
        Dictionary<string, object?> map, string key, string context, List<string> errors, out string value)
    {
        if (!map.TryGetValue(key, out var raw) || raw is null)
        {
            errors.Add($"{context} is missing required key '{key}'.");
            value = string.Empty;
            return false;
        }

        var text = ScalarToString(raw);
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add($"{context} has key '{key}' but its value must be a non-empty scalar, not a list or mapping.");
            value = string.Empty;
            return false;
        }

        value = text;
        return true;
    }

    private static string? TryGetOptionalString(Dictionary<string, object?> map, string key)
        => map.TryGetValue(key, out var raw) ? ScalarToString(raw) : null;

    private static string? ScalarToString(object? raw) => raw switch
    {
        null => null,
        string text => text,
        bool or int or long or double or DateTime => Convert.ToString(raw, CultureInfo.InvariantCulture),
        _ => null, // a mapping or list where a scalar belongs - callers turn this into an error
    };

    private static List<string> TryGetStringList(
        Dictionary<string, object?> map, string key, string fieldPath, List<string> errors)
    {
        var result = new List<string>();

        if (!map.TryGetValue(key, out var raw) || raw is null)
        {
            return result;
        }

        if (raw is not List<object?> list)
        {
            errors.Add($"'{fieldPath}' must be a list of strings.");
            return result;
        }

        foreach (var item in list)
        {
            if (item is string text && !string.IsNullOrWhiteSpace(text))
            {
                result.Add(text);
            }
            else
            {
                errors.Add($"'{fieldPath}' has an entry that is not a non-empty string.");
            }
        }

        return result;
    }

    /// <summary>
    /// Recursively scans a value for text that looks like a raw secret (a long hex token, or a
    /// known provider-key prefix). The manifest is committed to the user's repository, so any hit
    /// here is a hard error, not a warning - it stays out of the generic validation-error text so
    /// the secret itself is never echoed in full.
    /// </summary>
    private static List<string> FindRawSecrets(object? node, string contextDescription, string fieldPath)
    {
        var errors = new List<string>();
        CollectRawSecrets(node, contextDescription, fieldPath, errors);
        return errors;
    }

    private static void CollectRawSecrets(object? node, string contextDescription, string fieldPath, List<string> errors)
    {
        switch (node)
        {
            case string text:
                if (LooksLikeRawSecret(text))
                {
                    errors.Add(
                        $"{contextDescription} field '{fieldPath}' looks like a raw secret (starts with '{Preview(text)}'). " +
                        $"Use '{SecretRef.KeystorePrefix}<key>' or '{SecretRef.EnvironmentPrefix}<VAR>' instead - " +
                        "manifests are committed to the repository and must never carry secret values.");
                }

                break;

            case Dictionary<string, object?> map:
                foreach (var (key, value) in map)
                {
                    CollectRawSecrets(value, contextDescription, $"{fieldPath}.{key}", errors);
                }

                break;

            case List<object?> list:
                for (var i = 0; i < list.Count; i++)
                {
                    CollectRawSecrets(list[i], contextDescription, $"{fieldPath}[{i}]", errors);
                }

                break;
        }
    }

    private static bool LooksLikeRawSecret(string value)
    {
        var trimmed = value.Trim();

        // The manifest is allowed - required - to hold a pointer to a secret. Only the literal
        // value is disallowed, so the pointer syntax itself must never be flagged.
        if (trimmed.StartsWith(SecretRef.KeystorePrefix, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith(SecretRef.EnvironmentPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var prefix in SecretPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return trimmed.Length >= 32 && trimmed.All(Uri.IsHexDigit);
    }

    private static string Preview(string secret) => secret.Length <= 6 ? secret : secret[..6] + "...";
}
