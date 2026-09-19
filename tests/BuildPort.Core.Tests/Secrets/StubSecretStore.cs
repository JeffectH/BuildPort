using BuildPort.Core.Secrets;

namespace BuildPort.Core.Tests.Secrets;

/// <summary>Minimal in-memory <see cref="ISecretStore"/> for exercising <see cref="ChainedSecretResolver"/>.</summary>
public sealed class StubSecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values;

    public StubSecretStore(string name, bool isAvailable, Dictionary<string, string>? values = null)
    {
        Name = name;
        IsAvailable = isAvailable;
        _values = values ?? [];
    }

    public string Name { get; }

    public bool IsAvailable { get; }

    /// <summary>Keys the resolver actually asked this store for, in order. Used to assert skip behavior.</summary>
    public List<string> RequestedKeys { get; } = [];

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        RequestedKeys.Add(key);
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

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
