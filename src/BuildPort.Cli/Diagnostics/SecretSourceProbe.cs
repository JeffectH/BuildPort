using BuildPort.Core.Secrets;

namespace BuildPort.Cli.Diagnostics;

/// <summary>
/// Reports which store would supply a secret reference's value - never the value itself. Only
/// <see cref="ChainedSecretResolver"/> can actually resolve a reference, and it has no way to say
/// which store the value came from, only the value - so `secret list` (which must show "found in
/// env or keystore" without ever printing a value) walks the same stores in the same order here.
/// Keep this in sync with <see cref="ChainedSecretResolver.ResolveAsync"/>'s precedence
/// (environment override always wins) if that ever changes.
/// </summary>
public static class SecretSourceProbe
{
    public const string NotSet = "not set";

    public static async Task<string> DescribeSourceAsync(
        SecretRef reference, IReadOnlyList<ISecretStore> stores, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(stores);

        var environmentStore = stores.OfType<EnvironmentSecretStore>().FirstOrDefault();

        if (reference.Kind == SecretRefKind.Environment)
        {
            var value = environmentStore is null
                ? null
                : await environmentStore.GetAsync(reference.Key, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(value) ? NotSet : "env";
        }

        var overrideVariable = ChainedSecretResolver.ToEnvironmentVariableName(reference.Key);
        var overrideValue = environmentStore is null
            ? null
            : await environmentStore.GetAsync(overrideVariable, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(overrideValue))
        {
            return $"env override ({overrideVariable})";
        }

        foreach (var store in stores)
        {
            if (store is EnvironmentSecretStore || !store.IsAvailable)
            {
                continue;
            }

            var value = await store.GetAsync(reference.Key, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(value))
            {
                return store.Name;
            }
        }

        return NotSet;
    }
}
