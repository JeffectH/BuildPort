using BuildPort.Core.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class EnvironmentSecretStoreTests
{
    [Fact]
    public async Task GetAsync_VariableIsSet_ReturnsValue()
    {
        var variable = UniqueVariableName();
        using var scope = EnvironmentVariableScope.Set(variable, "the-value");
        var store = new EnvironmentSecretStore();

        var result = await store.GetAsync(variable, CancellationToken.None);

        Assert.Equal("the-value", result);
    }

    [Fact]
    public async Task GetAsync_VariableIsNotSet_ReturnsNull()
    {
        var variable = UniqueVariableName();
        var store = new EnvironmentSecretStore();

        var result = await store.GetAsync(variable, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_VariableIsEmptyString_ReturnsNull()
    {
        var variable = UniqueVariableName();
        using var scope = EnvironmentVariableScope.Set(variable, string.Empty);
        var store = new EnvironmentSecretStore();

        var result = await store.GetAsync(variable, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task SetAsync_ThrowsNotSupported()
    {
        var store = new EnvironmentSecretStore();

        await Assert.ThrowsAsync<NotSupportedException>(
            () => store.SetAsync(UniqueVariableName(), "value", CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_ThrowsNotSupported()
    {
        var store = new EnvironmentSecretStore();

        await Assert.ThrowsAsync<NotSupportedException>(
            () => store.DeleteAsync(UniqueVariableName(), CancellationToken.None));
    }

    private static string UniqueVariableName() => $"BUILDPORT_TEST_{Guid.NewGuid():N}";
}
