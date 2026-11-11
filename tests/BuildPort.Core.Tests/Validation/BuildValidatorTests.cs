using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

public sealed class BuildValidatorTests
{
    [Fact]
    public void Validate_ValidDirectoryArtifactWithUnityDefaults_Passes()
    {
        using var fixture = new UnityBuildFixture();
        var root = fixture.CreateValidBuild();

        var artifact = new ResolvedArtifact { Name = "windows_build", Kind = ArtifactKind.Directory, Path = root, SizeBytes = 0 };
        var definition = new ValidationDefinition { UnityDefaults = true };
        var logger = new RecordingLogger();

        var report = new BuildValidator(logger).Validate(definition, artifact);

        Assert.True(report.Succeeded);
        Assert.Contains(logger.Messages, m => m.Contains("Validation passed", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_SteamAppIdFile_IsRemovedAndBuildPasses()
    {
        using var fixture = new UnityBuildFixture();
        var root = fixture.CreateValidBuild();
        fixture.WriteFile("steam_appid.txt", "480");
        fixture.WriteFile("Game_Data/Plugins/STEAM_APPID.TXT", "480");

        var artifact = new ResolvedArtifact { Name = "windows_build", Kind = ArtifactKind.Directory, Path = root, SizeBytes = 0 };
        var logger = new RecordingLogger();

        var report = new BuildValidator(logger).Validate(new ValidationDefinition { UnityDefaults = true }, artifact);

        Assert.True(report.Succeeded);
        Assert.False(File.Exists(Path.Combine(root, "steam_appid.txt")));
        Assert.False(File.Exists(Path.Combine(root, "Game_Data", "Plugins", "STEAM_APPID.TXT")));
        Assert.Contains(logger.Messages, m => m.Contains("Removed", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_SteamAppIdFile_IsKeptWhenUnityDefaultsDisabled()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("steam_appid.txt", "480");

        var artifact = new ResolvedArtifact { Name = "windows_build", Kind = ArtifactKind.Directory, Path = fixture.Root, SizeBytes = 0 };

        new BuildValidator(new RecordingLogger()).Validate(new ValidationDefinition { UnityDefaults = false }, artifact);

        Assert.True(File.Exists(Path.Combine(fixture.Root, "steam_appid.txt")));
    }

    [Fact]
    public void Validate_FileArtifact_SkipsUnityChecksButStillRunsDeclarativeRules()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("build.zip", "not really a zip");
        var filePath = Path.Combine(fixture.Root, "build.zip");

        var artifact = new ResolvedArtifact { Name = "windows_zip", Kind = ArtifactKind.File, Path = filePath, SizeBytes = 0 };
        var definition = new ValidationDefinition
        {
            UnityDefaults = true,
            Rules = [new ValidationRuleDefinition { Required = ["*.zip"] }],
        };

        var report = new BuildValidator(new RecordingLogger()).Validate(definition, artifact);

        Assert.True(report.Succeeded);
        Assert.Contains(report.Details, d => d.Contains("Skipped Unity build-layout checks", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_MergesUnityAndDeclarativeErrorsIntoOneReport()
    {
        using var fixture = new UnityBuildFixture();
        // No exe/data folder at all except a crash handler, so the Unity check fails; also add a
        // forbidden declarative pattern match so both rule groups contribute an error.
        fixture.WriteFile("UnityCrashHandler64.exe", "handler");
        fixture.WriteFile("debug.pdb", "symbols");

        var artifact = new ResolvedArtifact { Name = "windows_build", Kind = ArtifactKind.Directory, Path = fixture.Root, SizeBytes = 0 };
        var definition = new ValidationDefinition
        {
            UnityDefaults = true,
            Rules = [new ValidationRuleDefinition { Forbidden = ["**/*.pdb"] }],
        };

        var report = new BuildValidator(new RecordingLogger()).Validate(definition, artifact);

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("found 0", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Contains("**/*.pdb", StringComparison.Ordinal));
        Assert.Equal(2, report.Errors.Count);
    }

    [Fact]
    public void Validate_UnityDefaultsDisabled_SkipsUnityChecksEntirely()
    {
        using var fixture = new UnityBuildFixture();
        // Would fail every Unity rule if it ran: no exe, a forbidden extension, a forbidden dir.
        fixture.WriteFile("junk.log", "junk");
        fixture.CreateDirectory("PlayerLogs");

        var artifact = new ResolvedArtifact { Name = "windows_build", Kind = ArtifactKind.Directory, Path = fixture.Root, SizeBytes = 0 };
        var definition = new ValidationDefinition { UnityDefaults = false };

        var report = new BuildValidator(new RecordingLogger()).Validate(definition, artifact);

        Assert.True(report.Succeeded);
    }
}
