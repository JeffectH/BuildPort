using BuildPort.Core.Manifest;
using Xunit;

namespace BuildPort.Core.Tests.Manifest;

public sealed class TemplateRendererTests
{
    [Fact]
    public void Render_SubstitutesKnownPlaceholders()
    {
        var renderer = TemplateRenderer.ForTarget(version: "1.2.3", game: "Game", target: "steam");

        var result = renderer.Render("{game}-{version}-{target}");

        Assert.Equal("Game-1.2.3-steam", result);
    }

    [Fact]
    public void Render_ExtraValuesFromDictionaryAreAvailable()
    {
        var renderer = TemplateRenderer.ForTarget(
            "1.0.0", "Game", "sftp", extraValues: new Dictionary<string, string> { ["branch"] = "release" });

        var result = renderer.Render("{game}/{branch}");

        Assert.Equal("Game/release", result);
    }

    [Fact]
    public void Render_DateAddedAutomaticallyInInvariantFormat()
    {
        var renderer = new TemplateRenderer();

        var result = renderer.Render("{date}");

        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", result);
    }

    [Fact]
    public void Render_DoubleBracesAreEscapedToLiteralBraces()
    {
        var renderer = TemplateRenderer.ForTarget("1.0.0", "Game", "steam");

        var result = renderer.Render("{{{version}}}");

        Assert.Equal("{1.0.0}", result);
    }

    [Fact]
    public void Render_UnknownPlaceholder_ThrowsWithAvailableNames()
    {
        var renderer = TemplateRenderer.ForTarget("1.0.0", "Game", "steam");

        var ex = Assert.Throws<FormatException>(() => renderer.Render("{nope}"));

        Assert.Contains("nope", ex.Message);
        Assert.Contains("version", ex.Message);
    }

    [Fact]
    public void Render_UnclosedBrace_ThrowsWithPosition()
    {
        var renderer = new TemplateRenderer();

        var ex = Assert.Throws<FormatException>(() => renderer.Render("build_{version"));

        Assert.Contains("position 6", ex.Message);
    }

    [Fact]
    public void Render_UnmatchedClosingBrace_Throws()
    {
        var renderer = new TemplateRenderer();

        Assert.Throws<FormatException>(() => renderer.Render("build}"));
    }

    [Fact]
    public void SanitizeFileName_ReplacesWindowsInvalidCharacters()
    {
        var sanitized = TemplateRenderer.SanitizeFileName("Skyline Rally: Redux");

        Assert.DoesNotContain(':', sanitized);
        Assert.Equal("Skyline Rally_ Redux", sanitized);
    }

    [Fact]
    public void SanitizeFileName_LeavesOrdinaryNameUnchanged()
    {
        var sanitized = TemplateRenderer.SanitizeFileName("MyGame_1.0.0");

        Assert.Equal("MyGame_1.0.0", sanitized);
    }
}
