using System.IO.Compression;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

/// <summary>
/// Regression: a Zip artifact is a single file, but the validator only recognised ArtifactKind.File
/// as such and walked the archive as if it were a directory. That broke validation for every cloud
/// and server target, since those all publish a zip.
/// </summary>
public sealed class BuildValidatorZipArtifactTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"buildport-zip-{Guid.NewGuid():N}");

    public BuildValidatorZipArtifactTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Validate_ZipArtifact_DoesNotThrowAndSkipsUnityLayoutChecks()
    {
        var zipPath = CreateZip();
        var artifact = new ResolvedArtifact
        {
            Name = "win_zip",
            Kind = ArtifactKind.Zip,
            Path = zipPath,
            SizeBytes = new FileInfo(zipPath).Length,
        };

        var report = new BuildValidator(new RecordingLogger())
            .Validate(new ValidationDefinition { UnityDefaults = true }, artifact);

        Assert.True(report.Succeeded, string.Join("; ", report.Errors));
        Assert.Contains(report.Details, detail => detail.Contains("single file", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_ZipArtifact_StillAppliesDeclarativeRulesToTheFileItself()
    {
        var zipPath = CreateZip();
        var artifact = new ResolvedArtifact
        {
            Name = "win_zip",
            Kind = ArtifactKind.Zip,
            Path = zipPath,
            SizeBytes = new FileInfo(zipPath).Length,
        };

        var definition = new ValidationDefinition
        {
            UnityDefaults = true,
            Rules = [new ValidationRuleDefinition { Artifact = "win_zip", Forbidden = ["*.zip"] }],
        };

        var report = new BuildValidator(new RecordingLogger()).Validate(definition, artifact);

        Assert.False(report.Succeeded);
    }

    private string CreateZip()
    {
        var contentDir = Path.Combine(_root, "content");
        Directory.CreateDirectory(contentDir);
        File.WriteAllText(Path.Combine(contentDir, "Game.exe"), "binary");

        var zipPath = Path.Combine(_root, "release.zip");
        ZipFile.CreateFromDirectory(contentDir, zipPath);
        return zipPath;
    }
}
