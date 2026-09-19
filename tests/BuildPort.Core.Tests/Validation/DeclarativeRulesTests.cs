using System.Security.Cryptography;
using BuildPort.Core.Manifest;
using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

public sealed class DeclarativeRulesTests
{
    [Fact]
    public void Validate_ForbiddenPatternWithMatch_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("debug.pdb", "symbols");
        fixture.WriteFile("Game.exe", "exe");

        var rules = new[] { new ValidationRuleDefinition { Forbidden = ["**/*.pdb"] } };
        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("**/*.pdb", StringComparison.Ordinal));
        Assert.Contains(report.Details, d => d.Contains("debug.pdb", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ForbiddenPatternWithNoMatch_Succeeds()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");

        var rules = new[] { new ValidationRuleDefinition { Forbidden = ["**/*.pdb"] } };
        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
    }

    [Fact]
    public void Validate_RequiredPatternWithNoMatch_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("readme.txt", "hi");

        var rules = new[] { new ValidationRuleDefinition { Required = ["*.exe"] } };
        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("*.exe", StringComparison.Ordinal) && e.Contains("no files", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RequiredPatternWithMatch_Succeeds()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");

        var rules = new[] { new ValidationRuleDefinition { Required = ["*.exe"] } };
        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
    }

    [Fact]
    public void Validate_FileHashMatchingOneOfSeveralExpectedValues_Succeeds()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("steam_api64.dll", "release sdk bytes");
        var actual = Sha256Of(Path.Combine(fixture.Root, "steam_api64.dll"));

        var rule = new ValidationRuleDefinition
        {
            FileHash = new FileHashRuleDefinition { Path = "steam_api64.dll", Sha256 = ["0000", actual] },
        };

        var report = DeclarativeRules.Validate([rule], "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
        Assert.Contains(report.Details, d => d.Contains(actual, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_FileHashMismatch_FailsAndReportsActualHash()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("steam_api64.dll", "debug sdk bytes");
        var actual = Sha256Of(Path.Combine(fixture.Root, "steam_api64.dll"));

        var rule = new ValidationRuleDefinition
        {
            FileHash = new FileHashRuleDefinition { Path = "steam_api64.dll", Sha256 = ["DEADBEEF"] },
        };

        var report = DeclarativeRules.Validate([rule], "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains(actual, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_FileHashFileMissing_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");

        var rule = new ValidationRuleDefinition
        {
            FileHash = new FileHashRuleDefinition { Path = "steam_api64.dll", Sha256 = ["DEADBEEF"] },
        };

        var report = DeclarativeRules.Validate([rule], "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("does not exist", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RuleScopedToDifferentArtifactIsSkipped()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("debug.pdb", "symbols");

        var rules = new[] { new ValidationRuleDefinition { Artifact = "vk_build", Forbidden = ["**/*.pdb"] } };
        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
    }

    [Fact]
    public void Validate_RuleWithNullArtifactAppliesToEveryArtifact()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("debug.pdb", "symbols");

        var rules = new[] { new ValidationRuleDefinition { Artifact = null, Forbidden = ["**/*.pdb"] } };
        var report = DeclarativeRules.Validate(rules, "any_artifact_name", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
    }

    [Fact]
    public void Validate_CollectsProblemsFromForbiddenRequiredAndFileHashInOneReport()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("debug.pdb", "symbols");
        // No *.exe present (required will fail), no steam_api64.dll (file hash will fail).

        var rules = new[]
        {
            new ValidationRuleDefinition
            {
                Forbidden = ["**/*.pdb"],
                Required = ["*.exe"],
                FileHash = new FileHashRuleDefinition { Path = "steam_api64.dll", Sha256 = ["DEADBEEF"] },
            },
        };

        var report = DeclarativeRules.Validate(rules, "windows_build", ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Equal(3, report.Errors.Count);
    }

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
