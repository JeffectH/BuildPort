using BuildPort.Core.Targets.Steam;
using Xunit;

namespace BuildPort.Core.Tests.Targets.Steam;

public sealed class SteamBuildScriptGeneratorTests
{
    [Fact]
    public void Generate_TypicalScript_ContainsExpectedStructure()
    {
        var script = new SteamBuildScript
        {
            AppId = "480",
            DepotId = "481",
            Description = "Update build to v1.0.0",
            ContentRoot = "C:/Builds/Game",
            BuildOutput = "C:/Builds/Game/steam-output",
            Branch = "playtest",
        };

        var vdf = SteamBuildScriptGenerator.Generate(script);

        Assert.Contains("\"AppBuild\"", vdf);
        Assert.Contains("\"AppID\" \"480\"", vdf);
        Assert.Contains("\"Desc\" \"Update build to v1.0.0\"", vdf);
        Assert.Contains("\"ContentRoot\" \"C:/Builds/Game\"", vdf);
        Assert.Contains("\"BuildOutput\" \"C:/Builds/Game/steam-output\"", vdf);
        Assert.Contains("\"SetLive\" \"playtest\"", vdf);
        Assert.Contains("\"Depots\"", vdf);
        Assert.Contains("\"481\"", vdf);
        Assert.Contains("\"FileMapping\"", vdf);
        Assert.Contains("\"LocalPath\" \"*\"", vdf);
        Assert.Contains("\"DepotPath\" \".\"", vdf);
        Assert.Contains("\"Recursive\" \"1\"", vdf);
    }

    [Fact]
    public void Generate_EmptyBranch_SetLiveIsEmptyString()
    {
        var script = new SteamBuildScript
        {
            AppId = "480",
            DepotId = "481",
            Description = "desc",
            ContentRoot = "C:/Builds/Game",
            BuildOutput = "C:/Builds/Game/out",
            Branch = null,
        };

        var vdf = SteamBuildScriptGenerator.Generate(script);

        Assert.Contains("\"SetLive\" \"\"", vdf);
    }

    [Fact]
    public void Generate_WindowsPathWithBackslashes_BackslashesAreNotDoubled()
    {
        var script = new SteamBuildScript
        {
            AppId = "480",
            DepotId = "481",
            Description = "desc",
            ContentRoot = @"C:\Builds\Game - 1.0",
            BuildOutput = @"C:\Builds\Game\steam-output",
        };

        var vdf = SteamBuildScriptGenerator.Generate(script);

        Assert.Contains("\"ContentRoot\" \"C:\\Builds\\Game - 1.0\"", vdf);
        Assert.DoesNotContain(@"C:\\Builds\\Game", vdf);
    }

    [Fact]
    public void Generate_DescriptionWithQuotes_QuotesAreEscaped()
    {
        var script = new SteamBuildScript
        {
            AppId = "480",
            DepotId = "481",
            Description = "Release \"1.0\" build",
            ContentRoot = "C:/Builds/Game",
            BuildOutput = "C:/Builds/Game/out",
        };

        var vdf = SteamBuildScriptGenerator.Generate(script);

        Assert.Contains("\"Desc\" \"Release \\\"1.0\\\" build\"", vdf);
    }

    [Fact]
    public void Generate_FileExclusions_EmittedAsSeparateEntriesInsideDepot()
    {
        var script = new SteamBuildScript
        {
            AppId = "480",
            DepotId = "481",
            Description = "desc",
            ContentRoot = "C:/Builds/Game",
            BuildOutput = "C:/Builds/Game/out",
            FileExclusions = ["*.pdb", "*.tmp"],
        };

        var vdf = SteamBuildScriptGenerator.Generate(script);

        Assert.Contains("\"FileExclusion\" \"*.pdb\"", vdf);
        Assert.Contains("\"FileExclusion\" \"*.tmp\"", vdf);
    }
}
