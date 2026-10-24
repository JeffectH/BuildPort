namespace BuildPort.Gui.Services;

/// <summary>
/// Everything the GUI remembers between runs. Secrets are deliberately absent: a value the user
/// asked to remember goes to the OS keystore, never into this file.
/// </summary>
public sealed record GuiSettings
{
    public double WindowWidth { get; init; } = 1100;

    public double WindowHeight { get; init; } = 760;

    public string Version { get; init; } = string.Empty;

    /// <summary>Used only inside description/path templates ({game}); no field for it in the UI.</summary>
    public string Game { get; init; } = "My Game";

    public SteamTabSettings Steam { get; init; } = new();

    public VkTabSettings Vk { get; init; } = new();

    public RtTabSettings Rt { get; init; } = new();
}

public sealed record SteamTabSettings
{
    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    /// <summary>One of <see cref="SteamVariants.Apps"/>.</summary>
    public string App { get; init; } = SteamVariants.Apps[0];

    /// <summary>One of <see cref="SteamVariants.Platforms"/>.</summary>
    public string Platform { get; init; } = SteamVariants.Platforms[0];

    public string AppId { get; init; } = string.Empty;

    public string DepotId { get; init; } = string.Empty;

    /// <summary>Steam branch to set live. Empty uploads the build without setting it live.</summary>
    public string Branch { get; init; } = string.Empty;

    public string Description { get; init; } = "Update build to v{version}";

    public string Username { get; init; } = string.Empty;

    public bool RememberPassword { get; init; } = true;

    /// <summary>Empty lets BuildPort download and cache steamcmd itself.</summary>
    public string SteamCmdPath { get; init; } = string.Empty;
}

public sealed record VkTabSettings
{
    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    /// <summary>Folder holding VK's build.ini and patch history.</summary>
    public string AssemblyFolder { get; init; } = string.Empty;

    public bool RememberToken { get; init; } = true;

    public string BsToolPath { get; init; } = string.Empty;
}

public sealed record RtTabSettings
{
    public bool Enabled { get; init; } = true;

    public string BuildFolder { get; init; } = string.Empty;

    /// <summary>Must live outside the build folder. Empty means a folder managed by BuildPort.</summary>
    public string ArtifactsFolder { get; init; } = string.Empty;

    public bool RememberToken { get; init; } = true;

    public string BuildToolPath { get; init; } = string.Empty;
}
