using BuildPort.Core.Artifacts;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;

namespace BuildPort.Cli.Composition;

/// <summary>
/// Builds the same shape of <see cref="TargetContext"/> that <see cref="ReleaseExecutor"/> builds
/// internally, for the two CLI flows that need one without going through
/// <see cref="ReleaseExecutor.ExecuteAsync"/> itself - <c>validate</c> and <c>publish --dry-run</c>
/// both only ever call <see cref="PreflightRunner.RunAsync"/>, never <see cref="ITarget.PublishAsync"/>,
/// so they cannot reuse <see cref="ReleaseExecutor"/>'s own (private) context builder.
/// </summary>
public static class TargetContextFactory
{
    public static Func<PublishPlanItem, ResolvedArtifact?, TargetContext> Create(
        CliContext context, bool dryRun, IReadOnlyDictionary<string, string> publishedUrls)
        => (item, artifact) => new TargetContext
        {
            Manifest = context.Manifest,
            Definition = item.Definition,
            Artifact = artifact,
            Secrets = context.Secrets,
            Processes = context.Processes,
            Tools = context.Tools,
            Logger = context.Logger,
            WorkDirectory = context.WorkDirectory,
            DryRun = dryRun,
            PublishedUrls = publishedUrls,
        };
}
