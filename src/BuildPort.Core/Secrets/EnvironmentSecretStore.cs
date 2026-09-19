namespace BuildPort.Core.Secrets;

/// <summary>
/// Reads secrets from process environment variables. This is how CI supplies secrets, and it is
/// always available, so it is the first store the resolver and the factory consider.
/// </summary>
public sealed class EnvironmentSecretStore : ISecretStore
{
    public string Name => "env";

    public bool IsAvailable => true;

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        var value = Environment.GetEnvironmentVariable(key);
        return Task.FromResult(string.IsNullOrEmpty(value) ? null : value);
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken)
        => throw new NotSupportedException(
            "Environment variables are set outside BuildPort. Set it in your shell before running BuildPort, " +
            "or as a pipeline secret in CI.");

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
        => throw new NotSupportedException(
            "Environment variables are set outside BuildPort. Unset it in your shell or remove the pipeline " +
            "secret in CI.");
}
