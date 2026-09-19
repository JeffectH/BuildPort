using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Targets;
using Xunit;

namespace BuildPort.Core.Tests.Pipeline;

public sealed class ReleaseReportTests
{
    [Fact]
    public void FromRun_RedactsSecretsInMessagesAndUrls()
    {
        const string secret = "top-secret-token-value";
        var redactor = new SecretRedactor();
        redactor.Register(secret);

        var manifest = BuildManifest();
        var targets = new[]
        {
            TargetResult.Failure("steam", $"Login failed for token {secret}."),
            TargetResult.Success("cloud", publicUrl: $"https://example.com/{secret}/build.zip"),
        };

        var report = ReleaseReport.FromRun(manifest, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1), targets, redactor);

        Assert.DoesNotContain(secret, report.Targets[0].Message!, StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Placeholder, report.Targets[0].Message!);
        Assert.DoesNotContain(secret, report.Targets[1].PublicUrl!, StringComparison.Ordinal);
    }

    [Fact]
    public void JsonRoundTrip_PreservesAllData()
    {
        var manifest = BuildManifest();
        var startedAt = new DateTimeOffset(2026, 9, 18, 12, 30, 0, TimeSpan.Zero);
        var targets = new[]
        {
            TargetResult.Success("cloud", message: "Uploaded.", publicUrl: "https://disk.yandex.ru/abc"),
            TargetResult.Failure("steam", "Login failed."),
            TargetResult.Skipped("sftp", "Cancelled."),
        };

        var original = ReleaseReport.FromRun(manifest, startedAt, TimeSpan.FromMinutes(3.5), targets, new SecretRedactor());

        var roundTripped = ReleaseReport.FromJson(original.ToJson());

        Assert.Equal(original.FormatVersion, roundTripped.FormatVersion);
        Assert.Equal(original.Version, roundTripped.Version);
        Assert.Equal(original.Game, roundTripped.Game);
        Assert.Equal(original.StartedAt, roundTripped.StartedAt);
        Assert.Equal(original.Duration, roundTripped.Duration);
        Assert.Equal(original.Targets.Count, roundTripped.Targets.Count);

        for (var i = 0; i < original.Targets.Count; i++)
        {
            Assert.Equal(original.Targets[i].TargetName, roundTripped.Targets[i].TargetName);
            Assert.Equal(original.Targets[i].Status, roundTripped.Targets[i].Status);
            Assert.Equal(original.Targets[i].Message, roundTripped.Targets[i].Message);
            Assert.Equal(original.Targets[i].PublicUrl, roundTripped.Targets[i].PublicUrl);
            Assert.Equal(original.Targets[i].Duration, roundTripped.Targets[i].Duration);
        }

        Assert.Equal(original.FullySucceeded, roundTripped.FullySucceeded);
        Assert.Equal(original.IsPartial, roundTripped.IsPartial);
    }

    [Fact]
    public void FromJson_UnsupportedFormatVersion_ThrowsFormatException()
    {
        var manifest = BuildManifest();
        var report = ReleaseReport.FromRun(
            manifest, DateTimeOffset.UtcNow, TimeSpan.Zero, [TargetResult.Success("cloud")], new SecretRedactor());

        var json = report.ToJson().Replace(
            $"\"FormatVersion\": {ReleaseReport.CurrentFormatVersion}",
            $"\"FormatVersion\": {ReleaseReport.CurrentFormatVersion + 1}");

        var ex = Assert.Throws<FormatException>(() => ReleaseReport.FromJson(json));
        Assert.Contains((ReleaseReport.CurrentFormatVersion + 1).ToString(), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadFromFile_MissingFile_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"buildport-missing-{Guid.NewGuid():N}.json");
        Assert.Throws<FileNotFoundException>(() => ReleaseReport.LoadFromFile(missingPath));
    }

    [Fact]
    public void PublicUrlsFromCloudTargets_SurviveIntoTheReport()
    {
        var manifest = BuildManifest();
        var targets = new[] { TargetResult.Success("cloud", publicUrl: "https://disk.yandex.ru/public/xyz") };

        var report = ReleaseReport.FromRun(manifest, DateTimeOffset.UtcNow, TimeSpan.Zero, targets, new SecretRedactor());
        var roundTripped = ReleaseReport.FromJson(report.ToJson());

        Assert.Equal("https://disk.yandex.ru/public/xyz", roundTripped.Targets.Single().PublicUrl);
        Assert.Contains("https://disk.yandex.ru/public/xyz", report.ToTable(), StringComparison.Ordinal);
    }

    [Fact]
    public void ToTable_PartialRelease_SaysSoExplicitly()
    {
        var manifest = BuildManifest();
        var targets = new[]
        {
            TargetResult.Success("cloud"),
            TargetResult.Failure("steam", "Login failed."),
        };

        var report = ReleaseReport.FromRun(manifest, DateTimeOffset.UtcNow, TimeSpan.Zero, targets, new SecretRedactor());

        Assert.True(report.IsPartial);
        Assert.Contains("PARTIAL", report.ToTable(), StringComparison.Ordinal);
        Assert.Equal(1, report.ExitCode);
    }

    private static ReleaseManifest BuildManifest() => new()
    {
        Version = "1.2.3",
        Game = "TestGame",
        Artifacts = new Dictionary<string, ArtifactDefinition>(),
        Targets = [],
    };
}
