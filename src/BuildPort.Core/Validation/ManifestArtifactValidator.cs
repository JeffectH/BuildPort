using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;

namespace BuildPort.Core.Validation;

/// <summary>
/// Connects <see cref="BuildValidator"/> to the <see cref="IArtifactValidator"/> seam the pipeline
/// depends on. The pipeline owns the abstraction and validation owns the implementation, so the
/// dependency points inward rather than the pipeline knowing about glob rules and SDK hashes.
/// </summary>
public sealed class ManifestArtifactValidator : IArtifactValidator
{
    private readonly BuildValidator _validator;
    private readonly IBuildPortLogger _logger;

    public ManifestArtifactValidator(BuildValidator validator, IBuildPortLogger logger)
    {
        _validator = validator;
        _logger = logger;
    }

    public Task<ArtifactValidationOutcome> ValidateAsync(
        ReleaseManifest manifest, ResolvedArtifact artifact, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var report = _validator.Validate(manifest.Validation, artifact);

        // Details are facts about the build (file count, size, detected SDK variant), not problems.
        // They belong in the log rather than in the pass/fail outcome the pipeline acts on.
        foreach (var detail in report.Details)
        {
            _logger.Info($"validation '{artifact.Name}': {detail}");
        }

        return Task.FromResult(new ArtifactValidationOutcome
        {
            Errors = report.Errors,
            Warnings = report.Warnings,
        });
    }
}
