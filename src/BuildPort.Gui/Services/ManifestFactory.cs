using BuildPort.Core.Manifest;

namespace BuildPort.Gui.Services;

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

    public static PlatformManifest CreateSteam(string version, string game, SteamTabSettings settings, ToolsSettings tools)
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
        AddIfSet(targetSettings, "description", settings.Description);
        AddIfSet(targetSettings, "steamcmd_path", tools.SteamCmdPath);

        return Create("steam", SteamTargetName, SteamPasswordKey, version, game, settings.BuildFolder, targetSettings,
            description: settings.Description);
    }

    public static PlatformManifest CreateVk(string version, string game, VkTabSettings settings, ToolsSettings tools)
    {
        var targetSettings = new Dictionary<string, object?>
        {
            ["token"] = "keystore:" + VkTokenKey,
            ["assembly_dir"] = settings.AssemblyFolder.Trim(),
        };
        AddIfSet(targetSettings, "bstool_path", tools.BsToolPath);

        return Create("vk", VkTargetName, VkTokenKey, version, game, settings.BuildFolder, targetSettings);
    }

    public static PlatformManifest CreateRt(string version, string game, RtTabSettings settings, ToolsSettings tools)
    {
        var targetSettings = new Dictionary<string, object?>
        {
            ["token"] = "keystore:" + RtTokenKey,
            ["locale"] = "russian",
        };
        AddIfSet(targetSettings, "artifacts_dir", settings.ArtifactsFolder);
        AddIfSet(targetSettings, "buildtool_path", tools.BuildToolPath);

        return Create("rtgames", RtTargetName, RtTokenKey, version, game, settings.BuildFolder, targetSettings);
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
        string version,
        string game,
        string buildFolder,
        Dictionary<string, object?> targetSettings,
        string description = "")
    {
        var manifest = new ReleaseManifest
        {
            Version = version.Trim(),
            Game = game,
            Description = description,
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
