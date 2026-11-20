using BuildPort.Core.Manifest;

namespace BuildPort.Gui.Services;

/// <summary>What is being released, the same for every platform.</summary>
public sealed record ReleaseInfo(string Version, string Description, string Game)
{
    /// <summary>The description as the stores will see it, or the template error when it cannot be rendered.</summary>
    public bool TryRenderDescription(out string text)
    {
        try
        {
            text = TemplateRenderer.ForTarget(Version.Trim(), Game, ManifestFactory.SteamTargetName).Render(Description);
            return true;
        }
        catch (FormatException ex)
        {
            text = ex.Message;
            return false;
        }
    }
}

/// <summary>One platform's in-memory release, built from the form on its tab.</summary>
public sealed record PlatformManifest
{
    public required ReleaseManifest Manifest { get; init; }

    /// <summary>Fake manifest path: only its folder is used (work files, last report).</summary>
    public required string ManifestPath { get; init; }

    public required string TargetName { get; init; }

    /// <summary>Keystore key (the part after "keystore:") the target reads its secret from.</summary>
    public required string SecretKey { get; init; }
}

/// <summary>
/// Builds the one-target manifest the existing engine expects, straight from the GUI fields,
/// so no release.yaml is involved. Settings values must be concrete Dictionary/List instances
/// because TargetSettings pattern-matches on them.
/// </summary>
public static class ManifestFactory
{
    public const string SteamTargetName = "steam";
    public const string VkTargetName = "vk";
    public const string RtTargetName = "rtgames";

    public const string SteamPasswordKey = "buildport/gui/steam/password";
    public const string VkTokenKey = "buildport/gui/vk/token";
    public const string RtTokenKey = "buildport/gui/rtgames/token";

    private const string ArtifactName = "build";

    public static PlatformManifest CreateSteam(ReleaseInfo release, SteamTabSettings settings, ToolsSettings tools)
    {
        var credentials = new Dictionary<string, object?>
        {
            ["username"] = settings.Username.Trim(),
            ["password"] = "keystore:" + SteamPasswordKey,
        };

        var targetSettings = new Dictionary<string, object?>
        {
            ["app_id"] = settings.AppId.Trim(),
            ["depot_id"] = settings.DepotId.Trim(),
            ["credentials"] = credentials,
        };
        AddIfSet(targetSettings, "branch", settings.Branch);
        AddIfSet(targetSettings, "steamcmd_path", tools.SteamCmdPath);

        // Tags the changelog with the profile it came from (e.g. "_SteamDeck"), so the Steam build history
        // tells builds from different profiles apart. The migrated single-profile user sees no change.
        if (!string.IsNullOrWhiteSpace(settings.SelectedProfile)
            && !string.Equals(settings.SelectedProfile, SteamTabSettings.DefaultProfileName, StringComparison.OrdinalIgnoreCase))
        {
            var suffix = new string(settings.SelectedProfile.Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (suffix.Length > 0)
            {
                targetSettings["description"] = release.Description + "_" + suffix;
            }
        }

        return Create("steam", SteamTargetName, SteamPasswordKey, release, settings.BuildFolder, targetSettings);
    }

    public static PlatformManifest CreateVk(ReleaseInfo release, VkTabSettings settings, ToolsSettings tools)
    {
        var targetSettings = new Dictionary<string, object?>
        {
            ["token"] = "keystore:" + VkTokenKey,
            ["assembly_dir"] = settings.AssemblyFolder.Trim(),
        };
        AddIfSet(targetSettings, "bstool_path", tools.BsToolPath);

        return Create("vk", VkTargetName, VkTokenKey, release, settings.BuildFolder, targetSettings);
    }

    public static PlatformManifest CreateRt(ReleaseInfo release, RtTabSettings settings, ToolsSettings tools)
    {
        var targetSettings = new Dictionary<string, object?>
        {
            ["token"] = "keystore:" + RtTokenKey,
            ["locale"] = "russian",
        };
        AddIfSet(targetSettings, "artifacts_dir", settings.ArtifactsFolder);
        AddIfSet(targetSettings, "buildtool_path", tools.BuildToolPath);

        return Create("rtgames", RtTargetName, RtTokenKey, release, settings.BuildFolder, targetSettings);
    }

    public static string WorkManifestPath(string platform)
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "BuildPort", "gui-work", platform, "release.yaml");
    }

    private static PlatformManifest Create(
        string type,
        string targetName,
        string secretKey,
        ReleaseInfo release,
        string buildFolder,
        Dictionary<string, object?> targetSettings)
    {
        var manifest = new ReleaseManifest
        {
            Version = release.Version.Trim(),
            Game = release.Game,
            Description = release.Description,
            Artifacts = new Dictionary<string, ArtifactDefinition>
            {
                [ArtifactName] = new ArtifactDefinition
                {
                    Name = ArtifactName,
                    Kind = ArtifactKind.Directory,
                    Path = buildFolder.Trim(),
                },
            },
            Validation = new ValidationDefinition { UnityDefaults = true },
            Targets =
            [
                new TargetDefinition
                {
                    Type = type,
                    Name = targetName,
                    Artifact = ArtifactName,
                    Settings = targetSettings,
                },
            ],
        };

        return new PlatformManifest
        {
            Manifest = manifest,
            ManifestPath = WorkManifestPath(targetName),
            TargetName = targetName,
            SecretKey = secretKey,
        };
    }

    private static void AddIfSet(Dictionary<string, object?> target, string key, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            target[key] = value.Trim();
        }
    }
}
