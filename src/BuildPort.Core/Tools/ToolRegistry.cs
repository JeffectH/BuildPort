namespace BuildPort.Core.Tools;

/// <summary>
/// The vendor tools BuildPort knows about. See docs/vendor-tools.md for how each one behaves
/// once running; this registry only covers how to obtain the binary.
/// </summary>
public static class ToolRegistry
{
    public const string SteamCmd = "steamcmd";
    public const string BuildTool = "buildtool";
    public const string BsTool = "bstool";

    /// <summary>
    /// SteamCMD is fetched from Valve's own permanent installer URLs. Valve updates the archive at
    /// each of these URLs in place, so no SHA-256 is pinned here - see <see cref="ToolSource.ExpectedSha256"/>.
    /// </summary>
    public static readonly ToolDefinition SteamCmdDefinition = new()
    {
        Id = SteamCmd,
        DisplayName = "SteamCMD",
        ExecutableFileName = "steamcmd.exe",
        RelativeExecutablePath = "steamcmd.exe",
        Sources = new Dictionary<string, ToolSource>(StringComparer.OrdinalIgnoreCase)
        {
            ["windows"] = new ToolSource
            {
                Url = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip",
                ArchiveKind = ToolArchiveKind.Zip,
                ExpectedSha256 = null,
            },
            ["linux"] = new ToolSource
            {
                Url = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz",
                ArchiveKind = ToolArchiveKind.TarGz,
                ExpectedSha256 = null,
            },
            ["osx"] = new ToolSource
            {
                Url = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_osx.tar.gz",
                ArchiveKind = ToolArchiveKind.TarGz,
                ExpectedSha256 = null,
            },
        },
        ManualInstallHint =
            "Download SteamCMD from https://developer.valvesoftware.com/wiki/SteamCMD and point BuildPort " +
            "at the extracted steamcmd.exe (Windows) / steamcmd.sh (Linux, macOS) by setting steamcmd_path on the steam target in the manifest.",
    };

    /// <summary>
    /// RTGames' buildtool. The archive is the partner portal's rolling "latest" build (buildtool.exe, bt-utils.dll
    /// and their DLLs), so no SHA-256 is pinned: it would go stale on the vendor's next release.
    /// </summary>
    public static readonly ToolDefinition BuildToolDefinition = new()
    {
        Id = BuildTool,
        DisplayName = "RTGames BuildTool",
        ExecutableFileName = "buildtool.exe",
        RelativeExecutablePath = "buildtool.exe",
        Sources = new Dictionary<string, ToolSource>(StringComparer.OrdinalIgnoreCase)
        {
            ["windows"] = new ToolSource
            {
                Url = "https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows/buildtool-latest.zip",
                ArchiveKind = ToolArchiveKind.Zip,
                ExpectedSha256 = null,
            },
        },
        ManualInstallHint =
            "Download BuildTool from your RTGames partner account and set buildtool_path on the rtgames target " +
            "in the manifest to buildtool.exe.",
    };

    /// <summary>
    /// VK Play's bstool.exe ships inside the GameCenter "guptools" archive (with its DLLs). The URL is a rolling
    /// latest build, so no SHA-256 is pinned.
    /// </summary>
    public static readonly ToolDefinition BsToolDefinition = new()
    {
        Id = BsTool,
        DisplayName = "VK Play bstool",
        ExecutableFileName = "bstool.exe",
        RelativeExecutablePath = "bstool.exe",
        Sources = new Dictionary<string, ToolSource>(StringComparer.OrdinalIgnoreCase)
        {
            ["windows"] = new ToolSource
            {
                Url = "https://static.gc.vkplay.ru/guptools/win64.zip",
                ArchiveKind = ToolArchiveKind.Zip,
                ExpectedSha256 = null,
            },
        },
        ManualInstallHint =
            "Download bstool from your VK Play GameCenter partner account and set bstool_path on the vk target " +
            "in the manifest to bstool.exe.",
    };

    public static readonly IReadOnlyDictionary<string, ToolDefinition> All =
        new Dictionary<string, ToolDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            [SteamCmd] = SteamCmdDefinition,
            [BuildTool] = BuildToolDefinition,
            [BsTool] = BsToolDefinition,
        };
}
