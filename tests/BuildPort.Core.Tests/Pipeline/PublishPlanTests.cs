using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Pipeline;

public sealed class PublishPlanTests
{
    [Fact]
    public void Build_MultipleTargets_KeepsManifestOrder()
    {
        var steam = new FakeTarget("steam");
        var sftp = new FakeTarget("sftp");
        var yandex = new FakeTarget("yandex-disk");

        var manifest = BuildManifest(targets:
        [
            Target("sftp", "sftp-drop"),
            Target("yandex-disk", "cloud"),
            Target("steam", "steam-playtest"),
        ]);

        var plan = PublishPlan.Build(manifest, [steam, sftp, yandex]);

        Assert.Equal(
            ["sftp-drop", "cloud", "steam-playtest"],
            plan.Items.Select(i => i.Definition.Name));
    }

    [Fact]
    public void Build_UnknownTargetType_ThrowsListingAvailableTypes()
    {
        var manifest = BuildManifest(targets: [Target("steam", "steam-playtest")]);

        var ex = Assert.Throws<PublishPlanException>(
            () => PublishPlan.Build(manifest, [new FakeTarget("sftp"), new FakeTarget("yandex-disk")]));

        Assert.Contains("steam-playtest", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'steam'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("sftp", ex.Message, StringComparison.Ordinal);
        Assert.Contains("yandex-disk", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_SelectedNamesFilter_KeepsOnlyRequestedInManifestOrder()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
            Target("yandex-disk", "cloud"),
        ]);

        var plan = PublishPlan.Build(
            manifest,
            [new FakeTarget("steam"), new FakeTarget("sftp"), new FakeTarget("yandex-disk")],
            selectedTargetNames: ["cloud", "steam-playtest"]);

        // Manifest order wins over the order the names were requested in.
        Assert.Equal(["steam-playtest", "cloud"], plan.Items.Select(i => i.Definition.Name));
    }

    [Fact]
    public void Build_SelectedNameNotInManifest_ThrowsListingAvailableNames()
    {
        var manifest = BuildManifest(targets:
        [
            Target("steam", "steam-playtest"),
            Target("sftp", "sftp-drop"),
        ]);

        var ex = Assert.Throws<PublishPlanException>(() => PublishPlan.Build(
            manifest,
            [new FakeTarget("steam"), new FakeTarget("sftp")],
            selectedTargetNames: ["does-not-exist"]));

        Assert.Contains("does-not-exist", ex.Message, StringComparison.Ordinal);
        Assert.Contains("steam-playtest", ex.Message, StringComparison.Ordinal);
        Assert.Contains("sftp-drop", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DescribeAsync_DirectoryArtifact_ReportsSizeWithoutRequiringPackaging()
    {
        var root = CreateTempDir();
        try
        {
            var buildDir = Path.Combine(root, "build");
            Directory.CreateDirectory(buildDir);
            File.WriteAllText(Path.Combine(buildDir, "a.bin"), new string('x', 12));

            var manifest = BuildManifest(
                artifacts: new Dictionary<string, ArtifactDefinition>
                {
                    ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
                },
                targets: [Target("sftp", "sftp-drop", artifact: "build")]);

            var plan = PublishPlan.Build(manifest, [new FakeTarget("sftp")]);
            var resolver = new ArtifactResolver(
                manifest, root, root, new ZipPackager(), new RecordingLogger(), new IdentityFileNameTemplate());

            var previews = await plan.DescribeAsync(resolver, CancellationToken.None);

            Assert.Single(previews);
            Assert.NotNull(previews[0].Artifact);
            Assert.Equal(12, previews[0].Artifact!.SizeBytes);
            Assert.True(previews[0].Artifact!.Materialized);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DescribeAsync_UnmaterializedZipArtifact_ReportsNoSizeAndDoesNotPackage()
    {
        var root = CreateTempDir();
        try
        {
            var buildDir = Path.Combine(root, "build");
            Directory.CreateDirectory(buildDir);
            File.WriteAllText(Path.Combine(buildDir, "a.bin"), "hello world");

            var manifest = BuildManifest(
                artifacts: new Dictionary<string, ArtifactDefinition>
                {
                    ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
                    ["zip"] = new()
                    {
                        Name = "zip",
                        Kind = ArtifactKind.Zip,
                        From = "build",
                        FileNameTemplate = "release.zip",
                    },
                },
                targets: [Target("sftp", "sftp-drop", artifact: "zip")]);

            var plan = PublishPlan.Build(manifest, [new FakeTarget("sftp")]);
            var resolver = new ArtifactResolver(
                manifest, root, root, new ZipPackager(), new RecordingLogger(), new IdentityFileNameTemplate());

            var previews = await plan.DescribeAsync(resolver, CancellationToken.None);

            Assert.Single(previews);
            Assert.NotNull(previews[0].Artifact);
            Assert.False(previews[0].Artifact!.Materialized);
            Assert.Null(previews[0].Artifact!.SizeBytes);

            // The point of the whole test: no zip should have been produced just to preview the plan.
            Assert.False(File.Exists(Path.Combine(root, "release.zip")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "BuildPortTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static ReleaseManifest BuildManifest(
        IReadOnlyDictionary<string, ArtifactDefinition>? artifacts = null,
        IReadOnlyList<TargetDefinition>? targets = null) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = artifacts ?? new Dictionary<string, ArtifactDefinition>(),
        Targets = targets ?? [],
    };

    private static TargetDefinition Target(string type, string name, string? artifact = null) => new()
    {
        Type = type,
        Name = name,
        Artifact = artifact,
        Settings = new Dictionary<string, object?>(),
    };

    private sealed class IdentityFileNameTemplate : IFileNameTemplate
    {
        public string Render(string template) => template;
    }
}
