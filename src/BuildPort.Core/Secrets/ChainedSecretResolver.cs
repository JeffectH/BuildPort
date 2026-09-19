using System.Text;
using BuildPort.Core.Diagnostics;

namespace BuildPort.Core.Secrets;

/// <summary>
/// Resolves a <see cref="SecretRef"/> against the stores handed to it, in the order CI needs:
/// an environment variable always wins over the keystore, so a pipeline can override a value a
/// developer set locally without touching the manifest.
/// </summary>
public sealed class ChainedSecretResolver : ISecretResolver
{
    /// <summary>Matches <see cref="EnvironmentSecretStore.Name"/>. Identifies that store within the chain.</summary>
    private const string EnvironmentStoreName = "env";

    private readonly IReadOnlyList<ISecretStore> _stores;
    private readonly SecretRedactor _redactor;

    public ChainedSecretResolver(IEnumerable<ISecretStore> stores, SecretRedactor redactor)
    {
        _stores = stores.ToList();
        _redactor = redactor;
    }

    /// <summary>
    /// Derives the environment variable name CI would use to override a keystore secret, e.g.
    /// "buildport/vk/token" becomes "BUILDPORT_VK_TOKEN". Public so the CLI can tell the user
    /// exactly which variable to set.
    /// </summary>
    public static string ToEnvironmentVariableName(string keystoreKey)
    {
        var builder = new StringBuilder(keystoreKey.Length);
        foreach (var ch in keystoreKey)
        {
            builder.Append(ch is '/' or '-' or '.' or ' ' ? '_' : char.ToUpperInvariant(ch));
        }

        return builder.ToString();
    }

    public async Task<string?> ResolveAsync(SecretRef secretRef, CancellationToken cancellationToken)
    {
        var value = secretRef.Kind switch
        {
            SecretRefKind.Environment => await ResolveFromEnvironmentStoreAsync(secretRef.Key, cancellationToken),
            SecretRefKind.Keystore => await ResolveFromKeystoreAsync(secretRef.Key, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(
                nameof(secretRef), secretRef.Kind, "Unknown secret reference kind."),
        };

        if (!string.IsNullOrEmpty(value))
        {
            _redactor.Register(value);
        }

        return value;
    }

    private async Task<string?> ResolveFromKeystoreAsync(string key, CancellationToken cancellationToken)
    {
        var overrideVariable = ToEnvironmentVariableName(key);
        var overrideValue = await ResolveFromEnvironmentStoreAsync(overrideVariable, cancellationToken);
        if (!string.IsNullOrEmpty(overrideValue))
        {
            return overrideValue;
        }

        foreach (var store in _stores)
        {
            if (store.Name == EnvironmentStoreName || !store.IsAvailable)
            {
                continue;
            }

            var value = await store.GetAsync(key, cancellationToken);
            if (!string.IsNullOrEmpty(value))
            {
                return value;
            }
        }

        return null;
    }

    private async Task<string?> ResolveFromEnvironmentStoreAsync(string variableName, CancellationToken cancellationToken)
    {
        var environmentStore = _stores.FirstOrDefault(s => s.Name == EnvironmentStoreName);
        return environmentStore is null ? null : await environmentStore.GetAsync(variableName, cancellationToken);
    }
}
