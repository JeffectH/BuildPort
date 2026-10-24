using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class ManifestSecretReferencesTests
{
    [Fact]
    public void Scan_FindsReferencesInTopLevelAndNestedSettings()
    {
        var manifest = BuildManifest(
        [
            TargetWith("steam", "steam-playtest", new Dictionary<string, object?>
            {
                ["credentials"] = new Dictionary<string, object?>
                {
                    ["username"] = "keystore:buildport/steam/username",
                    ["password"] = "keystore:buildport/steam/password",
                },
                ["app_id"] = "480",
            }),
            TargetWith("sftp", "server", new Dictionary<string, object?>
            {
                ["username"] = "env:BUILDPORT_SFTP_USER",
            }),
        ]);

        var usages = ManifestSecretReferences.Scan(manifest);

        Assert.Equal(3, usages.Count);
        Assert.Contains(usages, u => u.Reference == new SecretRef(SecretRefKind.Keystore, "buildport/steam/username"));
        Assert.Contains(usages, u => u.Reference == new SecretRef(SecretRefKind.Keystore, "buildport/steam/password"));
        Assert.Contains(usages, u => u.Reference == new SecretRef(SecretRefKind.Environment, "BUILDPORT_SFTP_USER"));
    }

    [Fact]
    public async Task DescribeAsync_NeverExposesTheSecretValue()
    {
        var manifest = BuildManifest(
        [
            TargetWith("sftp", "server", new Dictionary<string, object?>
            {
                ["username"] = "keystore:buildport/sftp/user",
            }),
        ]);

        var store = new StubSecretStore("dpapi", isAvailable: true, new Dictionary<string, string>
        {
            ["buildport/sftp/user"] = "top-secret-value",
        });

        var statuses = await ManifestSecretReferences.DescribeAsync(
            manifest, [new EnvironmentSecretStore(), store], CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.Equal(ManifestSecretSource.Keystore, status.Source);
        Assert.Equal("dpapi", status.SourceStoreName);

        var text = $"{status}";
        Assert.DoesNotContain("top-secret-value", text);
    }

    [Fact]
    public async Task DescribeAsync_EnvironmentOverrideForKeystoreSecret_ReportsEnvironment()
    {
        var manifest = BuildManifest(
        [
            TargetWith("steam", "steam", new Dictionary<string, object?>
            {
                ["password"] = "keystore:buildport/steam/password",
            }),
        ]);

        var overrideVariable = ChainedSecretResolver.ToEnvironmentVariableName("buildport/steam/password");
        var env = new StubSecretStore("env", isAvailable: true, new Dictionary<string, string>
        {
            [overrideVariable] = "ci-value",
        });

        var statuses = await ManifestSecretReferences.DescribeAsync(manifest, [env], CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.Equal(ManifestSecretSource.Environment, status.Source);
    }

    [Fact]
    public async Task DescribeAsync_NothingSet_ReportsNotSet()
    {
        var manifest = BuildManifest(
        [
            TargetWith("steam", "steam", new Dictionary<string, object?>
            {
                ["password"] = "keystore:buildport/steam/password",
            }),
        ]);

        var statuses = await ManifestSecretReferences.DescribeAsync(
            manifest, [new StubSecretStore("dpapi", isAvailable: true)], CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.Equal(ManifestSecretSource.NotSet, status.Source);
        Assert.Null(status.SourceStoreName);
    }

    private static ReleaseManifest BuildManifest(IReadOnlyList<TargetDefinition> targets) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = new Dictionary<string, ArtifactDefinition>(),
        Targets = targets,
    };

    private static TargetDefinition TargetWith(string type, string name, Dictionary<string, object?> settings) => new()
    {
        Type = type,
        Name = name,
        Artifact = null,
        Settings = settings,
    };
}
