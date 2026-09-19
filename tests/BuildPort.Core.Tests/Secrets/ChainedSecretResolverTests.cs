using BuildPort.Core.Diagnostics;
using BuildPort.Core.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class ChainedSecretResolverTests
{
    [Theory]
    [InlineData("buildport/vk/token", "BUILDPORT_VK_TOKEN")]
    [InlineData("buildport-vk.token name", "BUILDPORT_VK_TOKEN_NAME")]
    [InlineData("already_upper", "ALREADY_UPPER")]
    public void ToEnvironmentVariableName_ReplacesSeparatorsAndUppercases(string key, string expected)
    {
        Assert.Equal(expected, ChainedSecretResolver.ToEnvironmentVariableName(key));
    }

    [Fact]
    public async Task ResolveAsync_EnvironmentKind_ReadsFromEnvStore()
    {
        var envStore = new StubSecretStore("env", isAvailable: true, new Dictionary<string, string> { ["FOO"] = "bar" });
        var resolver = new ChainedSecretResolver([envStore], new SecretRedactor());

        var result = await resolver.ResolveAsync(new SecretRef(SecretRefKind.Environment, "FOO"), CancellationToken.None);

        Assert.Equal("bar", result);
    }

    [Fact]
    public async Task ResolveAsync_EnvironmentKind_MissingVariable_ReturnsNull()
    {
        var envStore = new StubSecretStore("env", isAvailable: true);
        var resolver = new ChainedSecretResolver([envStore], new SecretRedactor());

        var result = await resolver.ResolveAsync(new SecretRef(SecretRefKind.Environment, "FOO"), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ResolveAsync_KeystoreKind_EnvironmentOverridesKeystore()
    {
        var envStore = new StubSecretStore(
            "env", isAvailable: true, new Dictionary<string, string> { ["BUILDPORT_VK_TOKEN"] = "from-env" });
        var keystore = new StubSecretStore(
            "dpapi", isAvailable: true, new Dictionary<string, string> { ["buildport/vk/token"] = "from-store" });
        var resolver = new ChainedSecretResolver([envStore, keystore], new SecretRedactor());

        var result = await resolver.ResolveAsync(
            new SecretRef(SecretRefKind.Keystore, "buildport/vk/token"), CancellationToken.None);

        Assert.Equal("from-env", result);
        Assert.Empty(keystore.RequestedKeys); // override short-circuits before the keystore is asked
    }

    [Fact]
    public async Task ResolveAsync_KeystoreKind_FallsBackToKeystoreWhenNoOverride()
    {
        var envStore = new StubSecretStore("env", isAvailable: true);
        var keystore = new StubSecretStore(
            "dpapi", isAvailable: true, new Dictionary<string, string> { ["vk/token"] = "from-store" });
        var resolver = new ChainedSecretResolver([envStore, keystore], new SecretRedactor());

        var result = await resolver.ResolveAsync(new SecretRef(SecretRefKind.Keystore, "vk/token"), CancellationToken.None);

        Assert.Equal("from-store", result);
        Assert.Contains("vk/token", keystore.RequestedKeys);
    }

    [Fact]
    public async Task ResolveAsync_KeystoreKind_SkipsUnavailableStores()
    {
        var envStore = new StubSecretStore("env", isAvailable: true);
        var unavailable = new StubSecretStore(
            "dpapi", isAvailable: false, new Dictionary<string, string> { ["vk/token"] = "should-not-be-used" });
        var available = new StubSecretStore(
            "keychain", isAvailable: true, new Dictionary<string, string> { ["vk/token"] = "from-second-store" });
        var resolver = new ChainedSecretResolver([envStore, unavailable, available], new SecretRedactor());

        var result = await resolver.ResolveAsync(new SecretRef(SecretRefKind.Keystore, "vk/token"), CancellationToken.None);

        Assert.Equal("from-second-store", result);
        Assert.Empty(unavailable.RequestedKeys);
    }

    [Fact]
    public async Task ResolveAsync_NotConfiguredAnywhere_ReturnsNull()
    {
        var envStore = new StubSecretStore("env", isAvailable: true);
        var keystore = new StubSecretStore("dpapi", isAvailable: true);
        var resolver = new ChainedSecretResolver([envStore, keystore], new SecretRedactor());

        var result = await resolver.ResolveAsync(new SecretRef(SecretRefKind.Keystore, "vk/token"), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ResolveAsync_FoundValue_IsRegisteredWithRedactor()
    {
        var envStore = new StubSecretStore(
            "env", isAvailable: true, new Dictionary<string, string> { ["FOO"] = "s3cr3t-value" });
        var redactor = new SecretRedactor();
        var resolver = new ChainedSecretResolver([envStore], redactor);

        await resolver.ResolveAsync(new SecretRef(SecretRefKind.Environment, "FOO"), CancellationToken.None);

        Assert.Equal($"log line with {SecretRedactor.Placeholder} in it", redactor.Redact("log line with s3cr3t-value in it"));
    }
}
