using BuildPort.Core.Manifest;
using Xunit;

namespace BuildPort.Core.Tests.Manifest;

public sealed class ManifestVersionWriterTests
{
    [Fact]
    public void SetVersion_QuotedVersionWithComments_PreservesCommentsAndRestOfFileByteForByte()
    {
        const string original =
            "# top comment\r\n" +
            "version: \"0.9.10\" # release version\r\n" +
            "game: \"Skyline Rally\"\r\n" +
            "\r\n" +
            "targets:\r\n" +
            "  - type: sftp # sftp target\r\n" +
            "    version: \"nested, must not change\"\r\n";

        var updated = ManifestVersionWriter.SetVersion(original, "1.2.3");

        const string expected =
            "# top comment\r\n" +
            "version: \"1.2.3\" # release version\r\n" +
            "game: \"Skyline Rally\"\r\n" +
            "\r\n" +
            "targets:\r\n" +
            "  - type: sftp # sftp target\r\n" +
            "    version: \"nested, must not change\"\r\n";

        Assert.Equal(expected, updated);
    }

    [Fact]
    public void SetVersion_SingleQuotedValue_KeepsSingleQuotes()
    {
        const string original = "version: '0.1.0'\ngame: \"X\"\n";

        var updated = ManifestVersionWriter.SetVersion(original, "0.2.0");

        Assert.Equal("version: '0.2.0'\ngame: \"X\"\n", updated);
    }

    [Fact]
    public void SetVersion_UnquotedValue_KeepsUnquoted()
    {
        const string original = "version: 0.1.0\ngame: \"X\"\n";

        var updated = ManifestVersionWriter.SetVersion(original, "0.2.0");

        Assert.Equal("version: 0.2.0\ngame: \"X\"\n", updated);
    }

    [Fact]
    public void SetVersion_NestedVersionKeyUnderOtherSection_IsNotTouched()
    {
        const string original =
            "version: \"1.0.0\"\n" +
            "game: \"X\"\n" +
            "targets:\n" +
            "  - type: exec\n" +
            "    version: \"do-not-touch\"\n";

        var updated = ManifestVersionWriter.SetVersion(original, "1.0.1");

        Assert.Contains("    version: \"do-not-touch\"", updated);
        Assert.Contains("version: \"1.0.1\"", updated);
    }

    [Fact]
    public void SetVersion_NoTopLevelVersionKey_ThrowsClearError()
    {
        const string original = "game: \"X\"\ntargets:\n  - type: exec\n";

        var ex = Assert.Throws<InvalidOperationException>(() => ManifestVersionWriter.SetVersion(original, "1.0.0"));
        Assert.Contains("version", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
