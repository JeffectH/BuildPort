using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

public sealed class UnityBuildRulesTests
{
    [Fact]
    public void Validate_ValidUnityBuild_Passes()
    {
        using var fixture = new UnityBuildFixture();
        var root = fixture.CreateValidBuild();

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(root, isSingleFile: false));

        Assert.True(report.Succeeded);
        Assert.Contains("Game executable: Game.exe", report.Details);
        Assert.Contains(report.Details, d => d.StartsWith("Files:", StringComparison.Ordinal));
        Assert.Contains(report.Details, d => d.StartsWith("Size:", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ZeroGameExeWithOnlyCrashHandlerPresent_Fails()
    {
        using var fixture = new UnityBuildFixture();
        // Crash handler present (so ".exe is present at all"), but no real game exe.
        fixture.WriteFile("UnityCrashHandler64.exe", "fake crash handler");
        fixture.CreateDirectory("Game_Data");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("found 0", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_TwoGameExecutables_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe 1");
        fixture.WriteFile("Other.exe", "exe 2");
        fixture.CreateDirectory("Game_Data");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("found 2", StringComparison.Ordinal) && e.Contains("Game.exe") && e.Contains("Other.exe"));
    }

    [Fact]
    public void Validate_UnityCrashHandlerAloneWithNoDataFolderIsNotTreatedAsTheGameExecutable()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");
        fixture.WriteFile("UnityCrashHandler64.exe", "handler");
        fixture.CreateDirectory("Game_Data");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
        Assert.Contains("Game executable: Game.exe", report.Details);
    }

    [Fact]
    public void Validate_MissingDataFolder_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");
        // No Game_Data folder created.

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("Game_Data", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_NoExeAtAllSkipsWindowsCheckInsteadOfGuessing()
    {
        using var fixture = new UnityBuildFixture();
        // A plausible Linux Unity build: extensionless executable plus a _Data folder, no .exe anywhere.
        fixture.WriteFile("Game", "elf-ish bytes");
        fixture.CreateDirectory("Game_Data");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.True(report.Succeeded);
        Assert.Contains(report.Details, d => d.Contains("Skipped Windows executable", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_SteamAppIdTxtAnywhereInTree_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.CreateValidBuild();
        fixture.WriteFile("Game_Data/Plugins/steam_appid.txt", "480");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Details, d => d.Contains("Game_Data/Plugins/steam_appid.txt", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("leftover.log")]
    [InlineData("save1.save")]
    [InlineData("player.profile")]
    [InlineData("shader.cache")]
    [InlineData("download.tmp")]
    public void Validate_EachForbiddenExtension_Fails(string forbiddenFileName)
    {
        using var fixture = new UnityBuildFixture();
        fixture.CreateValidBuild();
        fixture.WriteFile($"Game_Data/{forbiddenFileName}", "junk");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Details, d => d.Contains(forbiddenFileName, StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_BurstDebugInformationDirectory_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.CreateValidBuild();
        fixture.CreateDirectory("Game_Data/il2cpp_BurstDebugInformation_DoNotShip");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("BurstDebugInformation_DoNotShip", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_PlayerLogsDirectory_Fails()
    {
        using var fixture = new UnityBuildFixture();
        fixture.CreateValidBuild();
        fixture.CreateDirectory("PlayerLogs");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("PlayerLogs", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ForbiddenFileListIsTruncatedAtTenWithRemainingCount()
    {
        using var fixture = new UnityBuildFixture();
        fixture.CreateValidBuild();
        for (var i = 0; i < 13; i++)
        {
            fixture.WriteFile($"Game_Data/junk{i:D2}.log", "junk");
        }

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Equal(10, report.Details.Count(d => d.StartsWith("Forbidden file:", StringComparison.Ordinal)));
        Assert.Contains(report.Details, d => d == "...and 3 more");
    }

    [Fact]
    public void Validate_NamesAndExtensionsAreCaseInsensitive()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.EXE", "exe");
        fixture.CreateDirectory("Game_DATA");
        fixture.WriteFile("junk.LOG", "junk");
        fixture.CreateDirectory("playerlogs");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        // Data folder matched case-insensitively, so the only errors are the forbidden file/directory.
        Assert.Equal(2, report.Errors.Count);
        Assert.Contains(report.Errors, e => e.Contains("forbidden runtime file", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Contains("forbidden directory", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_CollectsEveryProblemInOneReportRatherThanStoppingAtTheFirst()
    {
        using var fixture = new UnityBuildFixture();
        fixture.WriteFile("Game.exe", "exe");
        fixture.WriteFile("Other.exe", "exe2");
        // No _Data folder for either - but the exe-count error already short-circuits that specific
        // sub-check, so assert independently-triggerable problems (forbidden file + directory) all land.
        fixture.WriteFile("steam_appid.txt", "480");
        fixture.CreateDirectory("PlayerLogs");

        var report = UnityBuildRules.Validate(ArtifactFileTree.Walk(fixture.Root, isSingleFile: false));

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Contains("found 2", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Contains("forbidden runtime file", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Contains("forbidden directory", StringComparison.Ordinal));
        Assert.Equal(3, report.Errors.Count);
    }
}
