using BuildPort.Core.Hosting;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using BuildPort.Gui.Services;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class InMemorySecretStoreTests
{
    [Fact]
    public async Task GetAsync_ReturnsStoredValue_AndNullForMissingOrEmpty()
    {
        var store = new InMemorySecretStore(new Dictionary<string, string> { ["a"] = "1", ["b"] = string.Empty });

        Assert.Equal("1", await store.GetAsync("a", CancellationToken.None));
        Assert.Null(await store.GetAsync("b", CancellationToken.None));
        Assert.Null(await store.GetAsync("missing", CancellationToken.None));
    }

    [Fact]
    public async Task Session_TransientSecretResolvesAndIsRedacted()
    {
        const string key = "buildport/test/transient-secret";
        const string value = "transient-value-123";
        var workDir = Path.Combine(Path.GetTempPath(), "buildport-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var manifest = new ReleaseManifest
            {
                Version = "1",
                Game = "g",
                Artifacts = new Dictionary<string, ArtifactDefinition>(),
                Targets = [],
            };

            await using var session = ReleaseSessionFactory.ForManifest(
                manifest,
                Path.Combine(workDir, "release.yaml"),
                new ReleaseSessionOptions
                {
                    CreateLogger = redactor => new GuiBuildPortLogger(redactor),
                    TransientSecrets = new Dictionary<string, string> { [key] = value },
                });

            Assert.True(SecretRef.TryParse("keystore:" + key, out var secretRef, out _));
            var resolved = await session.Secrets.ResolveAsync(secretRef!, CancellationToken.None);

            Assert.Equal(value, resolved);
            Assert.DoesNotContain(value, session.Redactor.Redact($"token={value}"));
        }
        finally
        {
            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, recursive: true);
            }
        }
    }
}
