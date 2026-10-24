using System.Text.Json;
using BuildPort.Gui;
using BuildPort.Gui.Services;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class GuiSettingsTests
{
    [Fact]
    public void Serialized_ContainsNoSecretFields()
    {
        var json = JsonSerializer.Serialize(new GuiSettings());

        Assert.DoesNotContain("password", json.Replace("RememberPassword", string.Empty), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json.Replace("RememberToken", string.Empty), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RoundTrip_KeepsFormValues()
    {
        var settings = new GuiSettings
        {
            Version = "0.8.26",
            Steam = new SteamTabSettings { BuildFolder = @"C:\s", Username = "u", AppId = "7", DepotId = "8" },
            Vk = new VkTabSettings { AssemblyFolder = @"C:\a", RememberToken = false },
            Rt = new RtTabSettings { ArtifactsFolder = @"C:\r" },
        };

        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<GuiSettings>(json);

        Assert.Equal(json, JsonSerializer.Serialize(restored));
        Assert.Equal("0.8.26", restored!.Version);
        Assert.Equal(@"C:\a", restored.Vk.AssemblyFolder);
    }

    [Fact]
    public void Language_DefaultsToEnglishAndRoundTripsAsName()
    {
        Assert.Equal(UiLanguage.English, new GuiSettings().Language);

        var json = JsonSerializer.Serialize(new GuiSettings { Language = UiLanguage.Russian });

        Assert.Contains("\"Language\":\"Russian\"", json);
        Assert.Equal(UiLanguage.Russian, JsonSerializer.Deserialize<GuiSettings>(json)!.Language);
    }

    [Fact]
    public void Language_MissingFromOldSettings_IsEnglish()
        => Assert.Equal(UiLanguage.English, JsonSerializer.Deserialize<GuiSettings>("{\"Version\":\"1.0\"}")!.Language);
}
