using BuildPort.Core.Secrets;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class KeychainSecretStoreTests
{
    [Fact]
    public void IsAvailable_MatchesCurrentOperatingSystem()
    {
        var store = new KeychainSecretStore(new FakeProcessRunner());

        Assert.Equal(OperatingSystem.IsMacOS(), store.IsAvailable);
    }

    [Fact]
    public async Task GetAsync_Found_RunsSecurityFindGenericPasswordAndReturnsStdout()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "the-secret-value");
        var store = new KeychainSecretStore(runner);

        var result = await store.GetAsync("vk/token", CancellationToken.None);

        Assert.Equal("the-secret-value", result);
        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("security", spec.FileName);
        Assert.Equal(["find-generic-password", "-s", "BuildPort", "-a", "vk/token", "-w"], spec.Arguments);
    }

    [Fact]
    public async Task GetAsync_NotFound_ReturnsNullInsteadOfThrowing()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(44, "security: SecKeychainSearchCopyNext: The specified item could not be found in the keychain.");
        var store = new KeychainSecretStore(runner);

        var result = await store.GetAsync("vk/token", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_OtherFailure_Throws()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "security: keychain is locked.");
        var store = new KeychainSecretStore(runner);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.GetAsync("vk/token", CancellationToken.None));
    }

    [Fact]
    public async Task SetAsync_RunsSecurityAddGenericPasswordWithValueAsArgument()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var store = new KeychainSecretStore(runner);

        await store.SetAsync("vk/token", "the-value", CancellationToken.None);

        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("security", spec.FileName);
        Assert.Equal(["add-generic-password", "-U", "-s", "BuildPort", "-a", "vk/token", "-w", "the-value"], spec.Arguments);
    }

    [Fact]
    public async Task SetAsync_ToolFails_Throws()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "security: something went wrong.");
        var store = new KeychainSecretStore(runner);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SetAsync("vk/token", "value", CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_RunsSecurityDeleteGenericPassword()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var store = new KeychainSecretStore(runner);

        await store.DeleteAsync("vk/token", CancellationToken.None);

        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("security", spec.FileName);
        Assert.Equal(["delete-generic-password", "-s", "BuildPort", "-a", "vk/token"], spec.Arguments);
    }
}
