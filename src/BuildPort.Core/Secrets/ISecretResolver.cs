namespace BuildPort.Core.Secrets;

/// <summary>
/// Turns a <see cref="SecretRef"/> from the manifest into a value, registering it with the
/// redactor on the way out. Environment always wins over the keystore, so CI can override.
/// </summary>
public interface ISecretResolver
{
    /// <summary>Returns null when the secret is not configured anywhere.</summary>
    Task<string?> ResolveAsync(SecretRef secretRef, CancellationToken cancellationToken);
}
