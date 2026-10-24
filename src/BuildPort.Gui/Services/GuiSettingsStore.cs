using System.Text.Json;

namespace BuildPort.Gui.Services;

public static class GuiSettingsStore
{
    private static string SettingsPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "BuildPort", "gui-settings.json");
    }

    public static async Task<GuiSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var path = SettingsPath();
        if (!File.Exists(path))
        {
            return new GuiSettings();
        }

        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<GuiSettings>(json) ?? new GuiSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new GuiSettings();
        }
    }

    public static async Task SaveAsync(GuiSettings settings, CancellationToken cancellationToken)
    {
        var path = SettingsPath();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
    }
}
