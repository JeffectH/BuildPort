using BuildPort.Core.Manifest;

namespace BuildPort.Core.Secrets;

public sealed record ManifestSecretReferenceUsage
{
    public required string TargetName { get; init; }

    public required string SettingPath { get; init; }

    public required SecretRef Reference { get; init; }
}

public enum ManifestSecretSource
{
    NotSet,
    Environment,
    Keystore,
}

public sealed record ManifestSecretReferenceStatus
{
    public required SecretRef Reference { get; init; }

    public required IReadOnlyList<string> UsedByTargets { get; init; }

    public required ManifestSecretSource Source { get; init; }

    public string? SourceStoreName { get; init; }

    public string EnvironmentVariableName => ChainedSecretResolver.ToEnvironmentVariableName(Reference.Key);
}

public static class ManifestSecretReferences
{
    private const string EnvironmentStoreName = "env";

    public static IReadOnlyList<ManifestSecretReferenceUsage> Scan(ReleaseManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var usages = new List<ManifestSecretReferenceUsage>();
        foreach (var target in manifest.Targets)
        {
            Walk(target.Settings, target.Name, path: string.Empty, usages);
        }

        return usages;
    }

    public static async Task<IReadOnlyList<ManifestSecretReferenceStatus>> DescribeAsync(
        ReleaseManifest manifest, IReadOnlyList<ISecretStore> stores, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(stores);

        var usages = Scan(manifest);
        var results = new List<ManifestSecretReferenceStatus>();

        var groups = usages
            .GroupBy(u => u.Reference)
            .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var reference = group.Key;
            var usedBy = group
                .Select(u => u.TargetName)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();

            var (source, storeName) = await DescribeSourceAsync(reference, stores, cancellationToken).ConfigureAwait(false);

            results.Add(new ManifestSecretReferenceStatus
            {
                Reference = reference,
                UsedByTargets = usedBy,
                Source = source,
                SourceStoreName = storeName,
            });
        }

        return results;
    }

    private static async Task<(ManifestSecretSource Source, string? StoreName)> DescribeSourceAsync(
        SecretRef reference, IReadOnlyList<ISecretStore> stores, CancellationToken cancellationToken)
    {
        var environmentStore = stores.FirstOrDefault(s => s.Name == EnvironmentStoreName);

        if (reference.Kind == SecretRefKind.Environment)
        {
            var value = environmentStore is null
                ? null
                : await environmentStore.GetAsync(reference.Key, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(value)
                ? (ManifestSecretSource.NotSet, null)
                : (ManifestSecretSource.Environment, EnvironmentStoreName);
        }

        var overrideVariable = ChainedSecretResolver.ToEnvironmentVariableName(reference.Key);
        var overrideValue = environmentStore is null
            ? null
            : await environmentStore.GetAsync(overrideVariable, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(overrideValue))
        {
            return (ManifestSecretSource.Environment, EnvironmentStoreName);
        }

        foreach (var store in stores)
        {
            if (store.Name == EnvironmentStoreName || !store.IsAvailable)
            {
                continue;
            }

            var value = await store.GetAsync(reference.Key, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(value))
            {
                return (ManifestSecretSource.Keystore, store.Name);
            }
        }

        return (ManifestSecretSource.NotSet, null);
    }

    private static void Walk(object? node, string targetName, string path, List<ManifestSecretReferenceUsage> usages)
    {
        switch (node)
        {
            case string text:
                if (SecretRef.TryParse(text, out var reference, out _) && reference is not null)
                {
                    usages.Add(new ManifestSecretReferenceUsage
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
