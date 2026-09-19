namespace BuildPort.Core.Secrets;

/// <summary>
/// A place secrets live outside the repository and outside the manifest.
/// Every value handed out is registered with the redactor by the resolver, not by callers.
/// </summary>
public interface ISecretStore
{
    /// <summary>Short name shown in diagnostics, e.g. "dpapi" or "env".</summary>
    string Name { get; }

    /// <summary>False when the backing store cannot work here (wrong OS, no session keyring).</summary>
    bool IsAvailable { get; }

    Task<string?> GetAsync(string key, CancellationToken cancellationToken);

    Task SetAsync(string key, string value, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
