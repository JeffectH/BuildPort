using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;

namespace BuildPort.Cli.Diagnostics;

/// <summary>One secret pointer found in a target's settings, plus where it was found.</summary>
public sealed record SecretReferenceUsage
{
    public required string TargetName { get; init; }

    public required string SettingPath { get; init; }

    public required SecretRef Reference { get; init; }
}

/// <summary>
/// Finds every <see cref="SecretRef"/> pointer referenced by a manifest's targets. There is no
/// central "secrets:" section in <see cref="ReleaseManifest"/> - each target's settings holds its
/// own pointers (as raw scalars in <see cref="TargetDefinition.Settings"/>, exactly like
/// <c>ManifestLoader</c>'s own raw-secret scan walks that same shape) - so `doctor`, `secret list`
/// and `login` all need to discover them the same way: walk every setting value and keep whatever
/// parses as a "keystore:" or "env:" pointer.
/// </summary>
public static class SecretReferenceScanner
{
    /// <summary>Every secret pointer used anywhere in the manifest's targets, in target order.</summary>
    public static IReadOnlyList<SecretReferenceUsage> ScanManifest(ReleaseManifest manifest)
    {
        var usages = new List<SecretReferenceUsage>();
        foreach (var target in manifest.Targets)
        {
            usages.AddRange(ScanTarget(target));
        }

        return usages;
    }

    /// <summary>Every secret pointer used in one target's settings.</summary>
    public static IReadOnlyList<SecretReferenceUsage> ScanTarget(TargetDefinition target)
    {
        var usages = new List<SecretReferenceUsage>();
        Walk(target.Settings, target.Name, path: string.Empty, usages);
        return usages;
    }

    private static void Walk(object? node, string targetName, string path, List<SecretReferenceUsage> usages)
    {
        switch (node)
        {
            case string text:
                if (SecretRef.TryParse(text, out var reference, out _) && reference is not null)
                {
                    usages.Add(new SecretReferenceUsage
                    {
                        TargetName = targetName,
                        SettingPath = path.Length == 0 ? "?" : path,
                        Reference = reference,
                    });
                }

                break;

            case IReadOnlyDictionary<string, object?> map:
                foreach (var (key, value) in map)
                {
                    Walk(value, targetName, path.Length == 0 ? key : $"{path}.{key}", usages);
                }

                break;

            case IEnumerable<object?> list:
                var index = 0;
                foreach (var item in list)
                {
                    Walk(item, targetName, $"{path}[{index}]", usages);
                    index++;
                }

                break;
        }
    }
}
