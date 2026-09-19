using BuildPort.Core.Secrets;

namespace BuildPort.Core.Tests.Pipeline.Fakes;

/// <summary>No target in these pipeline tests reads a real secret, so this always reports "unset".</summary>
public sealed class NoOpSecretResolver : ISecretResolver
{
    public Task<string?> ResolveAsync(SecretRef secretRef, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);
}
