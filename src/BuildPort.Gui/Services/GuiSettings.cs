using System.Text.Json.Serialization;

namespace BuildPort.Gui.Services;

/// <summary>
/// Everything the GUI remembers between runs. Secrets are deliberately absent: a value the user
/// asked to remember goes to the OS keystore, never into this file.
/// </summary>
public sealed record GuiSettings
{
    public double WindowWidth { get; init; } = 1100;

    public double WindowHeight { get; init; } = 760;

    [JsonConverter(typeof(JsonStringEnumConverter<UiLanguage>))]
    public UiLanguage Language { get; init; } = UiLanguage.English;

    public string Version { get; init; } = string.Empty;

    /// <summary>Substituted for {game} in the description.</summary>
    public string Game { get; init; } = string.Empty;

    /// <summary>Build description shared by every platform; {version} and {game} are filled in.</summary>
    public string Description { get; init; } = "Update build to v{version}";

    public ToolsSettings Tools { get; init; } = new();

    public SteamTabSettings Steam { get; init; } = new();

    public VkTabSettings Vk { get; init; } = new();

    public RtTabSettings Rt { get; init; } = new();
}

public sealed record SteamTabSettings
{
    /// <summary>Name given to the one profile built from a pre-profile settings file.</summary>
    public const string DefaultProfileName = "Default";

    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    public string AppId { get; init; } = string.Empty;

    public string DepotId { get; init; } = string.Empty;

    /// <summary>Steam branch to set live. Empty uploads the build without setting it live.</summary>
    public string Branch { get; init; } = "default";

    /// <summary>
    /// Branches offered in the dropdown. Null means settings written before the list existed; the tab then
    /// starts from "default" instead of treating the old empty Branch as a deliberate "do not publish".
    /// </summary>
    public IReadOnlyList<string>? Branches { get; init; }

    public string Username { get; init; } = string.Empty;

    public bool RememberPassword { get; init; } = true;

    /// <summary>
    /// Per-target presets (PC, Steam Deck, macOS, playtest branch, …), each with its own App ID, Depot ID,
    /// build folder and branch list. Null means settings written before profiles existed; the tab then builds
    /// a single profile from the fields above instead.
    /// </summary>
    public IReadOnlyList<SteamProfileSettings>? Profiles { get; init; }

    /// <summary>Name of the profile selected when the window was last closed.</summary>
    public string SelectedProfile { get; init; } = string.Empty;
}

public sealed record SteamProfileSettings
{
    public required string Name { get; init; }

    public string AppId { get; init; } = string.Empty;

    public string DepotId { get; init; } = string.Empty;

    public string BuildFolder { get; init; } = string.Empty;

    public string Branch { get; init; } = "default";

    public IReadOnlyList<string>? Branches { get; init; }
}

public sealed record VkTabSettings
{
    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    /// <summary>Folder holding VK's build.ini and patch history.</summary>
    public string AssemblyFolder { get; init; } = string.Empty;

    public bool RememberToken { get; init; } = true;
}

public sealed record RtTabSettings
{
    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    /// <summary>Must live outside the build folder. Empty means a folder managed by BuildPort.</summary>
    public string ArtifactsFolder { get; init; } = string.Empty;

    public bool RememberToken { get; init; } = true;
}

/// <summary>Where the vendor tools live on this machine. Shared by every platform tab.</summary>
public sealed record ToolsSettings
{
    /// <summary>Empty lets BuildPort download steamcmd into its own cache on the first check.</summary>
    public string SteamCmdPath { get; init; } = string.Empty;

    public string BsToolPath { get; init; } = string.Empty;

    public string BuildToolPath { get; init; } = string.Empty;
}
