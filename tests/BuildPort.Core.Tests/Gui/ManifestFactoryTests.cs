using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using BuildPort.Gui.Services;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class ManifestFactoryTests
{
    private static readonly ReleaseInfo Release = new("0.8.26", "Update build to v{version}", "Game");

    [Fact]
    public void CreateSteam_BuildsOneDirectoryArtifactAndOneSteamTarget()
    {
        var settings = new SteamTabSettings
        {
            BuildFolder = @"C:\builds\steam",
            AppId = "1000",
            DepotId = "1001",
            Username = "builder",
            Branch = "default",
        };
        var tools = new ToolsSettings { SteamCmdPath = @"C:\tools\steamcmd.exe" };

        var created = ManifestFactory.CreateSteam(Release, settings, tools);

        var artifact = Assert.Single(created.Manifest.Artifacts).Value;
        Assert.Equal(ArtifactKind.Directory, artifact.Kind);
        Assert.Equal(@"C:\builds\steam", artifact.Path);

        var target = Assert.Single(created.Manifest.Targets);
        Assert.Equal("steam", target.Type);
        Assert.Equal(artifact.Name, target.Artifact);
        Assert.Equal("1000", target.Settings["app_id"]);
        Assert.Equal("1001", target.Settings["depot_id"]);
        Assert.Equal("default", target.Settings["branch"]);
        Assert.Equal(@"C:\tools\steamcmd.exe", target.Settings["steamcmd_path"]);

        var credentials = Assert.IsType<Dictionary<string, object?>>(target.Settings["credentials"]);
        Assert.Equal("builder", credentials["username"]);
        Assert.Equal("keystore:" + ManifestFactory.SteamPasswordKey, credentials["password"]);
    }

    [Fact]
    public void CreateSteam_EmptyOptionalFields_AreOmitted()
    {
        var created = ManifestFactory.CreateSteam(
            new ReleaseInfo("1.0", string.Empty, "Game"),
            new SteamTabSettings { BuildFolder = "x", AppId = "1", DepotId = "2", Username = "u", Branch = string.Empty },
            new ToolsSettings());

        var settings = Assert.Single(created.Manifest.Targets).Settings;
        Assert.DoesNotContain("branch", settings.Keys);
        Assert.DoesNotContain("steamcmd_path", settings.Keys);
        Assert.DoesNotContain("description", settings.Keys);
    }

    [Fact]
    public void SharedDescription_ReachesTheManifestOfEveryPlatform()
    {
        var steam = ManifestFactory.CreateSteam(Release, new SteamTabSettings { BuildFolder = "x", AppId = "1", DepotId = "2", Username = "u" }, new ToolsSettings());
        var vk = ManifestFactory.CreateVk(Release, new VkTabSettings { BuildFolder = "x", AssemblyFolder = "y" }, new ToolsSettings());
        var rt = ManifestFactory.CreateRt(Release, new RtTabSettings { BuildFolder = "x" }, new ToolsSettings());

        Assert.All([steam, vk, rt], created => Assert.Equal("Update build to v{version}", created.Manifest.Description));
    }

    [Theory]
    [InlineData("Update build to v{version}", "0.8.26", true, "Update build to v0.8.26")]
    [InlineData("{game} {version}", "1.0", true, "Game 1.0")]
    [InlineData("literal {{braces}}", "1.0", true, "literal {braces}")]
    [InlineData("broken {version", "1.0", false, null)]
    [InlineData("unknown {nope}", "1.0", false, null)]
    public void RenderDescription_FillsPlaceholders_OrReportsTheTemplateError(string template, string version, bool ok, string? expected)
    {
        var rendered = new ReleaseInfo(version, template, "Game").TryRenderDescription(out var text);

        Assert.Equal(ok, rendered);
        if (expected is not null)
        {
            Assert.Equal(expected, text);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
        }
    }

    [Fact]
    public void CreateVk_UsesKeystoreTokenReferenceAndAssemblyFolder()
    {
        var created = ManifestFactory.CreateVk(
            Release,
            new VkTabSettings { BuildFolder = @"C:\b\vk", AssemblyFolder = @"C:\b\assembly" },
            new ToolsSettings { BsToolPath = @"C:\t\bstool.exe" });

        var target = Assert.Single(created.Manifest.Targets);
        Assert.Equal("vk", target.Type);
        Assert.Equal("keystore:" + ManifestFactory.VkTokenKey, target.Settings["token"]);
        Assert.Equal(@"C:\b\assembly", target.Settings["assembly_dir"]);
        Assert.Equal(@"C:\t\bstool.exe", target.Settings["bstool_path"]);
    }

    [Fact]
    public void CreateRt_DefaultsToRussianLocaleAndKeystoreToken()
    {
        var created = ManifestFactory.CreateRt(
            Release,
            new RtTabSettings { BuildFolder = @"C:\b\rt", ArtifactsFolder = @"C:\b\art" },
            new ToolsSettings { BuildToolPath = @"C:\t\buildtool.exe" });

        var target = Assert.Single(created.Manifest.Targets);
        Assert.Equal("rtgames", target.Type);
        Assert.Equal("russian", target.Settings["locale"]);
        Assert.Equal(@"C:\b\art", target.Settings["artifacts_dir"]);
        Assert.Equal(@"C:\t\buildtool.exe", target.Settings["buildtool_path"]);
        Assert.Equal("keystore:" + ManifestFactory.RtTokenKey, target.Settings["token"]);
    }

    [Theory]
    [InlineData("steam")]
    [InlineData("vk")]
    [InlineData("rtgames")]
    public void SecretKey_IsAParseableKeystoreReference(string platform)
    {
        var created = platform switch
        {
            "steam" => ManifestFactory.CreateSteam(Release, new SteamTabSettings { BuildFolder = "x", AppId = "1", DepotId = "2", Username = "u" }, new ToolsSettings()),
            "vk" => ManifestFactory.CreateVk(Release, new VkTabSettings { BuildFolder = "x", AssemblyFolder = "y" }, new ToolsSettings()),
            _ => ManifestFactory.CreateRt(Release, new RtTabSettings { BuildFolder = "x" }, new ToolsSettings()),
        };

        Assert.True(SecretRef.TryParse("keystore:" + created.SecretKey, out var secretRef, out _));
        Assert.Equal(SecretRefKind.Keystore, secretRef!.Kind);
    }

    [Theory]
    [InlineData("Release", "PC", "1000", "1001")]
    [InlineData("Release", "Steam Deck", "1000", "1002")]
    [InlineData("Playtest", "PC", "2000", "2001")]
    [InlineData("Playtest", "Steam Deck", "2000", "2002")]
    [InlineData("Demo", "PC", "3000", "3001")]
    [InlineData("Demo", "Steam Deck", "3000", "3002")]
    public void SteamVariants_MapToTheIdsOfTheOldUploader(string app, string platform, string appId, string depotId)
    {
        Assert.True(SteamVariants.TryResolve(app, platform, out var ids));
        Assert.Equal((appId, depotId), ids);
    }
}
