namespace BuildPort.Core.Secrets;

/// <summary>
/// Holds secrets for the lifetime of one session and never persists them. A GUI uses it for a
/// value the user typed but did not ask to remember, so it resolves like any "keystore:" reference
/// without ever touching the OS keystore or disk.
/// </summary>
public sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values;

    public InMemorySecretStore(IReadOnlyDictionary<string, string> values)
    {
        _values = new Dictionary<string, string>(values, StringComparer.Ordinal);
    }

    public string Name => "memory";

    public bool IsAvailable => true;

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken)
        => Task.FromResult(_values.TryGetValue(key, out var value) && value.Length > 0 ? value : null);

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        _values.Remove(key);
        return Task.CompletedTask;
    }
}
