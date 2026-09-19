namespace BuildPort.Core.Secrets;

public enum SecretRefKind
{
    /// <summary>Looked up in the OS keystore under a BuildPort-scoped key.</summary>
    Keystore,

    /// <summary>Read from an environment variable. How CI supplies secrets.</summary>
    Environment,
}

/// <summary>
/// A pointer to a secret written in the manifest. The manifest never holds the value itself:
/// "keystore:buildport/vk/token" or "env:BUILDPORT_VK_TOKEN".
/// </summary>
public sealed record SecretRef(SecretRefKind Kind, string Key)
{
    public const string KeystorePrefix = "keystore:";
    public const string EnvironmentPrefix = "env:";

    public static bool TryParse(string? text, out SecretRef? secretRef, out string? error)
    {
        secretRef = null;
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Secret reference is empty.";
            return false;
        }

        var trimmed = text.Trim();

        if (trimmed.StartsWith(KeystorePrefix, StringComparison.OrdinalIgnoreCase))
        {
            var key = trimmed[KeystorePrefix.Length..].Trim();
            if (key.Length == 0)
            {
                error = $"'{text}' has no key after '{KeystorePrefix}'.";
                return false;
            }

            secretRef = new SecretRef(SecretRefKind.Keystore, key);
            return true;
        }

        if (trimmed.StartsWith(EnvironmentPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var key = trimmed[EnvironmentPrefix.Length..].Trim();
            if (key.Length == 0)
            {
                error = $"'{text}' has no variable name after '{EnvironmentPrefix}'.";
                return false;
            }

            secretRef = new SecretRef(SecretRefKind.Environment, key);
            return true;
        }

        error = $"'{text}' is not a secret reference. Use '{KeystorePrefix}<key>' or '{EnvironmentPrefix}<VAR>' " +
                "so the secret stays out of the manifest.";
        return false;
    }

    public override string ToString()
        => Kind == SecretRefKind.Keystore ? $"{KeystorePrefix}{Key}" : $"{EnvironmentPrefix}{Key}";
}
