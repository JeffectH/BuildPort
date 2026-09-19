using BuildPort.Cli.Composition;
using BuildPort.Cli.Rendering;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Pipeline;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `validate`: loads the manifest and runs real preflight - full connectivity/credential checks,
/// unlike <c>publish --dry-run</c>'s lighter pass - and publishes nothing. A fast "would this fly"
/// check for CI or a pre-push hook.
/// </summary>
public sealed class ValidateCommandHandler
{
    public async Task<int> RunAsync(CliContext context, IReadOnlyList<string>? targetFilter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Logger;

        PublishPlan plan;
        try
        {
            plan = PublishPlan.Build(context.Manifest, context.Targets, targetFilter);
        }
        catch (PublishPlanException ex)
        {
            foreach (var error in ex.Errors)
            {
                logger.Error(error);
            }

            return ExitCodes.Error;
        }

        var publishedUrls = new Dictionary<string, string>(StringComparer.Ordinal);

        // DryRun = false: validate exists to answer "would this actually work", so targets run
        // their full preflight (e.g. SftpTarget really connects) rather than the lighter pass
        // `publish --dry-run` accepts. PreflightAsync never mutates remote state either way.
        var contextFactory = TargetContextFactory.Create(context, dryRun: false, publishedUrls);

        PreflightRunResult result;
        try
        {
            result = await context.Preflight.RunAsync(context.Manifest, plan.Items, contextFactory, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            logger.Error("Cancelled.");
            return ExitCodes.Error;
        }

        PreflightPrinter.Print(logger, result.Results);

        return result.CanContinue ? ExitCodes.Success : ExitCodes.PreflightFailed;
    }
}
