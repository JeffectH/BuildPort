using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;

namespace BuildPort.Core.Tests.Pipeline.Fakes;

/// <summary>
/// Scripted <see cref="IArtifactValidator"/> - stands in for the not-yet-written
/// <c>BuildValidator</c>. Defaults to "no problems found" so most pipeline tests don't need to
/// think about validation at all.
/// </summary>
public sealed class FakeArtifactValidator : IArtifactValidator
{
    public Func<ReleaseManifest, ResolvedArtifact, ArtifactValidationOutcome> OnValidate { get; set; }
        = (_, _) => new ArtifactValidationOutcome();

    public List<ResolvedArtifact> Calls { get; } = [];

    public static FakeArtifactValidator ThatFails(params string[] errors)
    {
        var validator = new FakeArtifactValidator();
        validator.OnValidate = (_, _) => new ArtifactValidationOutcome { Errors = errors };
        return validator;
    }

    public static FakeArtifactValidator ThatThrows(Exception exception)
    {
        var validator = new FakeArtifactValidator();
        validator.OnValidate = (_, _) => throw exception;
        return validator;
    }

    public Task<ArtifactValidationOutcome> ValidateAsync(
        ReleaseManifest manifest, ResolvedArtifact artifact, CancellationToken cancellationToken)
    {
        Calls.Add(artifact);
        return Task.FromResult(OnValidate(manifest, artifact));
    }
}
