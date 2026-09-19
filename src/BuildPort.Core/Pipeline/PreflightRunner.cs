using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Targets;

namespace BuildPort.Core.Pipeline;

/// <summary>
/// Result of validating one artifact against the manifest's <c>validation:</c> rules.
/// Deliberately shaped like <see cref="PreflightResult"/> minus the target name - a target may
/// carry several problems, gathered without stopping at the first one, exactly like target
/// preflight itself.
/// </summary>
public sealed record ArtifactValidationOutcome
{
    public IReadOnlyList<string> Errors { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>
/// Narrow seam onto the not-yet-written <c>BuildPort.Core.Validation.BuildValidator</c>, being
/// built in parallel by someone else against <see cref="ReleaseManifest.Validation"/>
/// (forbidden/required glob patterns, the pinned-SDK file hash check, Unity build defaults).
/// <see cref="PreflightRunner"/> only needs "check this resolved artifact, tell me what's wrong" -
/// depending on this interface instead of the concrete validator means this file and its tests can
/// be finished without waiting on that one, and without coupling to its constructor shape. Wiring
/// a <c>BuildValidator</c>-backed implementation of this interface into the composition root is a
/// follow-up once both land - see the implementation report for the exact seam.
/// </summary>
public interface IArtifactValidator
{
    Task<ArtifactValidationOutcome> ValidateAsync(
        ReleaseManifest manifest, ResolvedArtifact artifact, CancellationToken cancellationToken);
}

/// <summary>Everything <see cref="PreflightRunner.RunAsync"/> found out about the plan.</summary>
public sealed record PreflightRunResult
{
    public required IReadOnlyList<PreflightResult> Results { get; init; }

    /// <summary>
    /// The <see cref="TargetContext"/> built for every plan item, keyed by target name, artifact
    /// included - built once here and reused for publishing so a target is never resolved twice.
    /// </summary>
    public required IReadOnlyDictionary<string, TargetContext> Contexts { get; init; }

    /// <summary>
    /// False when any target has a preflight error. Rule #1: this being false must block every
    /// target's upload, not just the one that failed.
    /// </summary>
    public bool CanContinue => Results.All(r => r.Succeeded);
}

/// <summary>
/// Runs preflight for every target in a <see cref="PublishPlan"/> before anything is uploaded.
/// Resolves and validates each target's artifact (through <see cref="IArtifactValidator"/>), then
/// calls the target's own <see cref="ITarget.PreflightAsync"/> - collecting every problem from
/// every target in one pass, because a user fixing a release should see the whole list once, not
/// one error per rerun.
/// </summary>
public sealed class PreflightRunner(ArtifactResolver artifactResolver, IArtifactValidator artifactValidator)
{
    /// <param name="manifest">The release manifest, handed to <see cref="IArtifactValidator"/> as-is.</param>
    /// <param name="items">Targets to preflight, in plan order.</param>
    /// <param name="contextFactory">
    /// Builds the <see cref="TargetContext"/> for one item once its artifact (if any) is resolved -
    /// the caller owns the pieces a context needs beyond the artifact (secrets, processes, tools,
    /// logger, work directory, dry-run flag, accumulated published URLs), so this runner does not
    /// need to know about them.
    /// </param>
    /// <param name="cancellationToken">
    /// Honored between targets. Unlike cancellation during publishing, a cancellation here is not
    /// converted into a report - nothing has been uploaded yet, so there is nothing partial to
    /// describe; the exception simply propagates to the caller.
    /// </param>
    public async Task<PreflightRunResult> RunAsync(
        ReleaseManifest manifest,
        IReadOnlyList<PublishPlanItem> items,
        Func<PublishPlanItem, ResolvedArtifact?, TargetContext> contextFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(contextFactory);

        var results = new List<PreflightResult>(items.Count);
        var contexts = new Dictionary<string, TargetContext>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var targetName = item.Definition.Name;
            var errors = new List<string>();
            var warnings = new List<string>();
            var details = new List<string>();
            ResolvedArtifact? artifact = null;

            if (item.Definition.Artifact is { } artifactName)
            {
                try
                {
                    artifact = await artifactResolver.ResolveAsync(artifactName, cancellationToken)
                        .ConfigureAwait(false);
                    details.Add($"Artifact '{artifactName}': '{artifact.Path}' ({artifact.SizeBytes} bytes).");
                }
                catch (OperationCanceledException)
                {
                    throw; // a real cancellation, not a per-target preflight problem
                }
                catch (Exception ex)
                {
                    // A target's preflight must not be able to bring down the whole run - the
                    // manifest already guarantees the artifact name exists, so a failure here is
                    // something concrete (missing folder, cyclic 'from', bad template), and it is
                    // reported by name instead of throwing out of RunAsync.
                    errors.Add(
                        $"Resolving artifact '{artifactName}' for target '{targetName}' failed with " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }

                if (artifact is not null)
                {
                    try
                    {
                        var outcome = await artifactValidator
                            .ValidateAsync(manifest, artifact, cancellationToken)
                            .ConfigureAwait(false);
                        errors.AddRange(outcome.Errors);
                        warnings.AddRange(outcome.Warnings);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        errors.Add(
                            $"Validating artifact '{artifactName}' for target '{targetName}' failed with " +
                            $"{ex.GetType().Name}: {ex.Message}");
                    }
                }
            }

            var context = contextFactory(item, artifact);

            if (errors.Count == 0)
            {
                try
                {
                    var preflight = await item.Target.PreflightAsync(context, cancellationToken).ConfigureAwait(false);
                    errors.AddRange(preflight.Errors);
                    warnings.AddRange(preflight.Warnings);
                    details.AddRange(preflight.Details);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Same rule as resolving/validating the artifact above: a throwing target must
                    // turn into a named preflight error, not a crash of the whole preflight pass.
                    errors.Add($"Preflight for target '{targetName}' threw {ex.GetType().Name}: {ex.Message}");
                }
            }

            results.Add(new PreflightResult
            {
                TargetName = targetName,
                Errors = errors,
                Warnings = warnings,
                Details = details,
            });
            contexts[targetName] = context;
        }

        return new PreflightRunResult { Results = results, Contexts = contexts };
    }
}
