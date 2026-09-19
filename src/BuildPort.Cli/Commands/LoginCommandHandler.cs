using BuildPort.Cli.Composition;
using BuildPort.Cli.Diagnostics;
using BuildPort.Cli.Secrets;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Secrets;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `login &lt;target-name&gt;`: convenience over `secret set` for one target at a time - finds every
/// "keystore:" secret the named target's settings reference and prompts for each in turn. An
/// "env:" reference cannot be logged in to (there is nothing for BuildPort to store; the value has
/// to come from the shell or CI), so those are reported and skipped rather than attempted.
/// </summary>
public sealed class LoginCommandHandler
{
    private readonly ISecretInputReader _input;

    public LoginCommandHandler(ISecretInputReader input)
    {
        _input = input;
    }

    public async Task<int> RunAsync(CliContext context, string targetName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetName);

        var logger = context.Logger;
        var target = context.Manifest.Targets.FirstOrDefault(t => t.Name == targetName);
        if (target is null)
        {
            var available = string.Join(
                ", ", context.Manifest.Targets.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
            logger.Error($"No target named '{targetName}' in the manifest. Targets defined: {available}.");
            return ExitCodes.Error;
        }

        var references = SecretReferenceScanner.ScanTarget(target)
            .Select(u => u.Reference)
            .Distinct()
            .ToList();

        var keystoreRefs = references.Where(r => r.Kind == SecretRefKind.Keystore).ToList();
        var environmentRefs = references.Where(r => r.Kind == SecretRefKind.Environment).ToList();

        foreach (var envRef in environmentRefs)
        {
            logger.Warning(
                $"'{targetName}' uses {envRef}, which reads an environment variable - set " +
                $"'{envRef.Key}' in your shell or CI, 'login' cannot store it.");
        }

        if (keystoreRefs.Count == 0)
        {
            logger.Info($"'{targetName}' has no keystore secrets to log in to.");
            return ExitCodes.Success;
        }

        var store = context.SecretStores.FirstOrDefault(s => s.IsAvailable && s is not EnvironmentSecretStore);
        if (store is null)
        {
            logger.Error(
                "No OS keystore is available on this platform. Set the equivalent 'env:' variables " +
                "instead - see docs/secrets.md for the naming rule.");
            return ExitCodes.Error;
        }

        foreach (var reference in keystoreRefs)
        {
            var value = await _input.ReadAsync($"Value for '{reference.Key}' ({store.Name}): ", cancellationToken)
                .ConfigureAwait(false);
            if (string.IsNullOrEmpty(value))
            {
                logger.Warning($"No value entered for '{reference.Key}' - left unchanged.");
                continue;
            }

            await store.SetAsync(reference.Key, value, cancellationToken).ConfigureAwait(false);
            logger.Info($"Stored secret '{reference.Key}' in '{store.Name}'.");
        }

        return ExitCodes.Success;
    }
}
