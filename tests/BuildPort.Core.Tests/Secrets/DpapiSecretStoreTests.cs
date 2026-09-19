using BuildPort.Core.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class DpapiSecretStoreTests
{
    [Fact]
    public void IsAvailable_MatchesCurrentOperatingSystem()
    {
        var store = new DpapiSecretStore();

        Assert.Equal(OperatingSystem.IsWindows(), store.IsAvailable);
    }

    [WindowsOnlyFact]
    public async Task SetAsync_ThenGetAsync_RoundTripsValue()
    {
        var store = new DpapiSecretStore();
        var key = UniqueKey();

        try
        {
            await store.SetAsync(key, "the-secret-value", CancellationToken.None);
            var result = await store.GetAsync(key, CancellationToken.None);

            Assert.Equal("the-secret-value", result);
        }
        finally
        {
            await store.DeleteAsync(key, CancellationToken.None);
        }
    }

    [WindowsOnlyFact]
    public async Task GetAsync_UnknownKey_ReturnsNull()
    {
        var store = new DpapiSecretStore();

        var result = await store.GetAsync(UniqueKey(), CancellationToken.None);

        Assert.Null(result);
    }

    [WindowsOnlyFact]
    public async Task DeleteAsync_UnknownKey_DoesNotThrow()
    {
        var store = new DpapiSecretStore();

        await store.DeleteAsync(UniqueKey(), CancellationToken.None);
    }

    [WindowsOnlyFact]
    public async Task GetAsync_EntryIsNotValidBase64_ThrowsMentioningStorePath()
    {
        var store = new DpapiSecretStore();
        var key = UniqueKey();
        using var entry = StoreEntryScope.AddRaw(key, "not-valid-base64!!!");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.GetAsync(key, CancellationToken.None));

        Assert.Contains("secrets.json", ex.Message);
    }

    [WindowsOnlyFact]
    public async Task GetAsync_EntryDoesNotDecrypt_ThrowsExplainingDifferentAccountOrMachine()
    {
        var store = new DpapiSecretStore();
        var key = UniqueKey();

        // Valid base64, but not a real DPAPI blob: Unprotect fails the same way it would for a
        // value that really was encrypted under a different Windows account or on another machine.
        var bogus = Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        using var entry = StoreEntryScope.AddRaw(key, bogus);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.GetAsync(key, CancellationToken.None));

        Assert.Contains(key, ex.Message);
        Assert.Contains("account", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [WindowsOnlyFact]
    public async Task GetAsync_FileIsNotValidJson_ThrowsMentioningStorePath()
    {
        using var backup = SecretsFileBackup.Capture();
        File.WriteAllText(backup.FilePath, "not json {{{");
        var store = new DpapiSecretStore();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.GetAsync(UniqueKey(), CancellationToken.None));

        Assert.Contains(backup.FilePath, ex.Message);
    }

    private static string UniqueKey() => $"buildport-tests/{Guid.NewGuid():N}";
}
