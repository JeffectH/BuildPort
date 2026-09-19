using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BuildPort.Core.Secrets;

/// <summary>
/// Windows keystore backed by DPAPI. Values live in a JSON file under the user's profile, each
/// one protected with <see cref="ProtectedData"/> under <see cref="DataProtectionScope.CurrentUser"/>,
/// so a copy of the file is useless without the same Windows account on the same machine.
/// </summary>
public sealed class DpapiSecretStore : ISecretStore
{
    /// <summary>
    /// Fixed application entropy mixed into every DPAPI call. It is not a secret by itself (DPAPI's
    /// real protection is the user's own account), just a namespace so another app's use of DPAPI on
    /// the same profile can't be unprotected with BuildPort's calls, or vice versa. Pattern carried
    /// over from RTGamesUploader, where it has been in production use.
    /// </summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("BuildPort.Secret.v1");

    public string Name => "dpapi";

    public bool IsAvailable => OperatingSystem.IsWindows();

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotWindows();
        }

        var store = LoadStore();
        if (!store.TryGetValue(key, out var protectedBase64))
        {
            return Task.FromResult<string?>(null);
        }

        var value = Unprotect(key, protectedBase64);
        return Task.FromResult<string?>(value);
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotWindows();
        }

        var store = LoadStore();
        store[key] = Protect(value);
        SaveStore(store);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotWindows();
        }

        var store = LoadStore();
        if (store.Remove(key))
        {
            SaveStore(store);
        }

        return Task.CompletedTask;
    }

    private static PlatformNotSupportedException NotWindows()
        => new(
            "The 'dpapi' secret store only works on Windows. Use the 'keychain' store on macOS, " +
            "'secret-tool' on Linux, or an 'env:' secret reference instead.");

    private static string GetStorePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "BuildPort", "secrets.json");
    }

    private static Dictionary<string, string> LoadStore()
    {
        var path = GetStorePath();
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var json = File.ReadAllText(path);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"'{path}' is not valid JSON and can't be read as the BuildPort secret store. " +
                "Delete or repair the file, then set your secrets again.", ex);
        }
    }

    private static void SaveStore(Dictionary<string, string> store)
    {
        var path = GetStorePath();
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        // The file itself carries no extra ACL beyond what the OS gives a new file in the user's
        // profile: DPAPI's CurrentUser scope is what actually keeps another account from reading
        // the values, so a copied file decrypts to nothing useful without that account's key.
        var json = JsonSerializer.Serialize(store);
        File.WriteAllText(path, json);
    }

    [SupportedOSPlatform("windows")]
    private static string Protect(string value)
    {
        var plainBytes = Encoding.UTF8.GetBytes(value);
        var protectedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    [SupportedOSPlatform("windows")]
    private static string Unprotect(string key, string protectedBase64)
    {
        byte[] protectedBytes;
        try
        {
            protectedBytes = Convert.FromBase64String(protectedBase64);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException(
                $"'{GetStorePath()}' has a corrupted entry for secret '{key}'. " +
                $"Set it again with 'buildport secret set {key}'.", ex);
        }

        try
        {
            var plainBytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(
                $"Secret '{key}' was encrypted under a different Windows account or on a different " +
                $"machine, so it can't be decrypted here. Set it again with 'buildport secret set {key}'.", ex);
        }
    }
}
