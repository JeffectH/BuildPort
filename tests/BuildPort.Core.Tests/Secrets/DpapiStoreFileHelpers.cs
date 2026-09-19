using System.Text.Json;

namespace BuildPort.Core.Tests.Secrets;

/// <summary>Mirrors the store location DpapiSecretStore computes internally, for tests that poke the file directly.</summary>
internal static class DpapiStoreFile
{
    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BuildPort", "secrets.json");
}

/// <summary>
/// Backs up the whole secrets file (or notes its absence) and restores it exactly on Dispose, so a
/// test that has to corrupt the real file to exercise an error path never loses a developer's
/// actual secrets.
/// </summary>
public sealed class SecretsFileBackup : IDisposable
{
    private readonly byte[]? _originalBytes;

    private SecretsFileBackup(byte[]? originalBytes)
    {
        _originalBytes = originalBytes;
        FilePath = DpapiStoreFile.FilePath;
    }

    public string FilePath { get; }

    public static SecretsFileBackup Capture()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DpapiStoreFile.FilePath)!);
        var bytes = File.Exists(DpapiStoreFile.FilePath) ? File.ReadAllBytes(DpapiStoreFile.FilePath) : null;
        return new SecretsFileBackup(bytes);
    }

    public void Dispose()
    {
        if (_originalBytes is null)
        {
            File.Delete(FilePath);
        }
        else
        {
            File.WriteAllBytes(FilePath, _originalBytes);
        }
    }
}

/// <summary>Adds one raw entry to the secrets file under a throwaway key and removes exactly that key on Dispose.</summary>
public sealed class StoreEntryScope : IDisposable
{
    private readonly string _key;

    private StoreEntryScope(string key) => _key = key;

    public static StoreEntryScope AddRaw(string key, string rawValue)
    {
        var path = DpapiStoreFile.FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var store = ReadStore(path);
        store[key] = rawValue;
        File.WriteAllText(path, JsonSerializer.Serialize(store));
        return new StoreEntryScope(key);
    }

    public void Dispose()
    {
        var path = DpapiStoreFile.FilePath;
        if (!File.Exists(path))
        {
            return;
        }

        var store = ReadStore(path);
        store.Remove(_key);
        File.WriteAllText(path, JsonSerializer.Serialize(store));
    }

    private static Dictionary<string, string> ReadStore(string path)
        => File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
                ?? new Dictionary<string, string>()
            : new Dictionary<string, string>();
}
