using BuildPort.Cli.Composition;
using BuildPort.Cli.Diagnostics;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Secrets;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `secret list`: every secret key the manifest's targets reference, where its value would be
/// found (env or which keystore), and the CI override environment variable name for a keystore
/// key. Never prints a value.
/// </summary>
public sealed class SecretListCommandHandler
{
    public async Task<int> RunAsync(CliContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Logger;
        var usages = SecretReferenceScanner.ScanManifest(context.Manifest);

        if (usages.Count == 0)
        {
            logger.Info("No secret references found in this manifest's targets.");
            return ExitCodes.Success;
        }

        var groups = usages
            .GroupBy(u => u.Reference)
            .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var reference = group.Key;
            var usedBy = string.Join(
                ", ", group.Select(u => u.TargetName).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal));

            var source = await SecretSourceProbe.DescribeSourceAsync(reference, context.SecretStores, cancellationToken)
                .ConfigureAwait(false);

            var overrideHint = reference.Kind == SecretRefKind.Keystore
                ? $", CI override env var: {ChainedSecretResolver.ToEnvironmentVariableName(reference.Key)}"
                : string.Empty;

            logger.Info($"{reference}  [{source}]  used by: {usedBy}{overrideHint}");
        }

        return ExitCodes.Success;
    }
}
