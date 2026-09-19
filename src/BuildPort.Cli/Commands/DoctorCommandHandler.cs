using BuildPort.Cli.Composition;
using BuildPort.Cli.Diagnostics;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Secrets;
using BuildPort.Core.Tools;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `doctor`: diagnoses the environment against this manifest - which vendor tools are on disk,
/// which secrets the manifest references actually resolve, and (when an
/// <see cref="ISecretLeakScanner"/> implementation exists) where plaintext credentials might be
/// sitting on disk. Never prints a secret value.
/// </summary>
public sealed class DoctorCommandHandler
{
    public async Task<int> RunAsync(CliContext context, string? scanPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Logger;
        var problemFound = false;

        logger.Info("== Vendor tools ==");
        foreach (var definition in ToolRegistry.All.Values.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            var installed = await context.Tools.IsInstalledAsync(definition.Id, cancellationToken).ConfigureAwait(false);
            if (installed)
            {
                logger.Info($"[found]   {definition.DisplayName} ({definition.Id})");
            }
            else
            {
                logger.Warning($"[missing] {definition.DisplayName} ({definition.Id}). {definition.ManualInstallHint}");
            }
        }

        logger.Info(string.Empty);
        logger.Info("== Secrets referenced by the manifest ==");
        var usages = SecretReferenceScanner.ScanManifest(context.Manifest);
        var distinctReferences = usages
            .Select(u => u.Reference)
            .Distinct()
            .OrderBy(r => r.ToString(), StringComparer.Ordinal)
            .ToList();

        if (distinctReferences.Count == 0)
        {
            logger.Info("No secret references found in this manifest's targets.");
        }

        foreach (var reference in distinctReferences)
        {
            var value = await context.Secrets.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
            var overrideHint = reference.Kind == SecretRefKind.Keystore
                ? $" (CI override: {ChainedSecretResolver.ToEnvironmentVariableName(reference.Key)})"
                : string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                problemFound = true;
                logger.Error($"[missing] {reference}{overrideHint}");
            }
            else
            {
                logger.Info($"[set]     {reference}{overrideHint}");
            }
        }

        logger.Info(string.Empty);
        logger.Info("== Plaintext secret scan ==");
        var scanner = new SecretLeakScanner(logger);
        var effectiveScanPath = scanPath ?? context.ManifestDirectory;

        var findings = await scanner.ScanAsync(effectiveScanPath, cancellationToken).ConfigureAwait(false);
        if (findings.Count == 0)
        {
            logger.Info($"No plaintext secrets found under '{effectiveScanPath}'.");
        }
        else
        {
            problemFound = true;

            // One vendor log line can match several rules, and a log has hundreds of lines. Printing
            // every match verbatim buries the point under repetition, so group by file and reason
            // and show where to look instead.
            var groups = findings
                .GroupBy(f => (f.FilePath, f.Description, f.Remediation))
                .OrderBy(g => g.Key.FilePath, StringComparer.OrdinalIgnoreCase);

            foreach (var group in groups)
            {
                var lines = group.Select(f => f.Line).Where(l => l.HasValue).Select(l => l!.Value).Order().ToList();
                var where = lines.Count switch
                {
                    0 => string.Empty,
                    1 => $" (line {lines[0]})",
                    <= 3 => $" (lines {string.Join(", ", lines)})",
                    _ => $" ({lines.Count} lines, first at {lines[0]})",
                };

                logger.Error($"[leak] {group.Key.FilePath}{where}");
                logger.Error($"        {group.Key.Description.TrimEnd('.')}. {group.Key.Remediation}");
            }
        }

        return problemFound ? ExitCodes.Error : ExitCodes.Success;
    }
}
