using BuildPort.Core.Secrets;

namespace BuildPort.Core.Tests.Fakes;

/// <summary>Scripted stand-in for <see cref="ISecretResolver"/>: returns whatever was configured for a ref, null otherwise.</summary>
public sealed class FakeSecretResolver : ISecretResolver
{
    private readonly Dictionary<SecretRef, string> _values = [];

    /// <summary>Every reference asked for, in order. Used to assert a target actually resolved what it needed.</summary>
    public List<SecretRef> Requests { get; } = [];

    public void Set(SecretRef secretRef, string value) => _values[secretRef] = value;

    public Task<string?> ResolveAsync(SecretRef secretRef, CancellationToken cancellationToken)
    {
        Requests.Add(secretRef);
        return Task.FromResult(_values.TryGetValue(secretRef, out var value) ? value : null);
    }
}
