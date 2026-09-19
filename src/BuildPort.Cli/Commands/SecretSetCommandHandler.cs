using BuildPort.Cli.Secrets;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Secrets;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `secret set &lt;key&gt;`: stores one value in the platform's native keystore. Needs no manifest -
/// a key is just a keystore path, not tied to any one release.yaml - so unlike the other commands
/// this one does not take a <see cref="Composition.CliContext"/>. The value is never accepted as a
/// command-line argument (see <see cref="ISecretInputReader"/>) - only typed interactively with no
/// echo, or piped in via redirected stdin.
/// </summary>
public sealed class SecretSetCommandHandler
{
    private readonly ISecretInputReader _input;

    public SecretSetCommandHandler(ISecretInputReader input)
    {
        _input = input;
    }

    public async Task<int> RunAsync(
        IBuildPortLogger logger, IReadOnlyList<ISecretStore> stores, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var store = stores.FirstOrDefault(s => s.IsAvailable && s is not EnvironmentSecretStore);
        if (store is null)
        {
            logger.Error(
                "No OS keystore is available on this platform. Set the equivalent 'env:' variable " +
                "instead - see docs/secrets.md for the naming rule.");
            return ExitCodes.Error;
        }

        var value = await _input.ReadAsync($"Value for '{key}' ({store.Name}): ", cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(value))
        {
            logger.Error("No value entered. Nothing was stored.");
            return ExitCodes.Error;
        }

        await store.SetAsync(key, value, cancellationToken).ConfigureAwait(false);
        logger.Info($"Stored secret '{key}' in '{store.Name}'. Reference it in the manifest as 'keystore:{key}'.");
        return ExitCodes.Success;
    }
}
