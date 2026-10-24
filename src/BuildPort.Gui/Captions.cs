namespace BuildPort.Gui;

/// <summary>Upper-case field captions derived from the labels in <see cref="UiText"/>.</summary>
public static class Caps
{
    public static string Version => Up(UiText.VersionLabel);
    public static string Description => Up(UiText.DescriptionLabel);
    public static string App => Up(UiText.SteamAppLabel);
    public static string Platform => Up(UiText.SteamPlatformLabel);
    public static string SteamLogin => Up(UiText.SteamUsernameLabel);
    public static string SteamPassword => Up(UiText.SteamPasswordLabel);
    public static string AppId => Up(UiText.SteamAppIdLabel);
    public static string DepotId => Up(UiText.SteamDepotIdLabel);
    public static string BuildFolder => Up(UiText.BuildFolderLabel);
    public static string Branch => Up(UiText.SteamBranchLabel);
    public static string VkAssembly => Up(UiText.VkAssemblyLabel);
    public static string VkToken => Up(UiText.VkTokenLabel);
    public static string RtArtifacts => Up(UiText.RtArtifactsLabel);
    public static string RtToken => Up(UiText.RtTokenLabel);
    public static string Language => Up(UiText.LanguageLabel);

    private static string Up(string label) => label.TrimEnd(':').ToUpperInvariant();
}
