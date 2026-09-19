using BuildPort.Core.Diagnostics;
using BuildPort.Core.Targets;

namespace BuildPort.Cli.Rendering;

/// <summary>Prints a set of <see cref="PreflightResult"/>s to an <see cref="IBuildPortLogger"/>, shared by `validate` and `publish --dry-run`.</summary>
public static class PreflightPrinter
{
    public static void Print(IBuildPortLogger logger, IReadOnlyList<PreflightResult> results)
    {
        foreach (var result in results)
        {
            var status = result.Succeeded ? "OK" : "FAILED";
            logger.Info($"preflight '{result.TargetName}': {status}");

            foreach (var detail in result.Details)
            {
                logger.Info($"  - {detail}");
            }

            foreach (var warning in result.Warnings)
            {
                logger.Warning($"  ! {warning}");
            }

            foreach (var error in result.Errors)
            {
                logger.Error($"  x {error}");
            }
        }

        var failed = results.Count(r => !r.Succeeded);
        logger.Info(failed == 0
            ? $"All {results.Count} target(s) passed preflight."
            : $"{failed} of {results.Count} target(s) failed preflight.");
    }
}
