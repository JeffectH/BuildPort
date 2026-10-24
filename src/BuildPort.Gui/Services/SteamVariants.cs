namespace BuildPort.Gui.Services;

/// <summary>
/// The Steam apps and depots the old Steam uploader (upload_build_gui.ps1, Get-SelectedTarget)
/// offered. Selecting a variant prefills the IDs; the user can still edit them.
/// </summary>
public static class SteamVariants
{
    public static readonly IReadOnlyList<string> Apps = ["Release", "Playtest", "Demo"];

    public static readonly IReadOnlyList<string> Platforms = ["PC", "Steam Deck"];

    private static readonly Dictionary<(string App, string Platform), (string AppId, string DepotId)> Ids = new()
    {
        [("Release", "PC")] = ("1000", "1001"),
        [("Release", "Steam Deck")] = ("1000", "1002"),
        [("Playtest", "PC")] = ("2000", "2001"),
        [("Playtest", "Steam Deck")] = ("2000", "2002"),
        [("Demo", "PC")] = ("3000", "3001"),
        [("Demo", "Steam Deck")] = ("3000", "3002"),
    };

    public static bool TryResolve(string app, string platform, out (string AppId, string DepotId) ids)
        => Ids.TryGetValue((app, platform), out ids);
}
