namespace BuildPort.Gui;

/// <summary>Upper-case field captions derived from the labels in <see cref="UiText"/>.</summary>
public static class Caps
{
    public static readonly string Version = Up(UiText.VersionLabel);
    public static readonly string Description = Up(UiText.DescriptionLabel);
    public static readonly string App = Up(UiText.SteamAppLabel);
    public static readonly string Platform = Up(UiText.SteamPlatformLabel);
    public static readonly string SteamLogin = Up(UiText.SteamUsernameLabel);
    public static readonly string SteamPassword = Up(UiText.SteamPasswordLabel);
    public static readonly string AppId = Up(UiText.SteamAppIdLabel);
    public static readonly string DepotId = Up(UiText.SteamDepotIdLabel);
    public static readonly string BuildFolder = Up(UiText.BuildFolderLabel);
    public static readonly string Branch = Up(UiText.SteamBranchLabel);
    public static readonly string VkAssembly = Up(UiText.VkAssemblyLabel);
    public static readonly string VkToken = Up(UiText.VkTokenLabel);
    public static readonly string RtArtifacts = Up(UiText.RtArtifactsLabel);
    public static readonly string RtToken = Up(UiText.RtTokenLabel);

    private static string Up(string label) => label.TrimEnd(':').ToUpperInvariant();
}
