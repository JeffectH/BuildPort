using BuildPort.Core.Secrets;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class SecretToolSecretStoreTests
{
    [Fact]
    public void IsAvailable_MatchesCurrentOperatingSystem()
    {
        var store = new SecretToolSecretStore(new FakeProcessRunner());

        Assert.Equal(OperatingSystem.IsLinux(), store.IsAvailable);
    }

    [Fact]
    public async Task GetAsync_Found_RunsSecretToolLookupAndReturnsStdout()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0, "the-secret-value");
        var store = new SecretToolSecretStore(runner);

        var result = await store.GetAsync("vk/token", CancellationToken.None);

        Assert.Equal("the-secret-value", result);
        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("secret-tool", spec.FileName);
        Assert.Equal(["lookup", "service", "buildport", "account", "vk/token"], spec.Arguments);
    }

    [Fact]
    public async Task GetAsync_NonZeroExit_ReturnsNull()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1);
        var store = new SecretToolSecretStore(runner);

        var result = await store.GetAsync("vk/token", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAsync_EmptyStdout_ReturnsNull()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var store = new SecretToolSecretStore(runner);

        var result = await store.GetAsync("vk/token", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task SetAsync_PassesValueViaStandardInputNotArguments()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var store = new SecretToolSecretStore(runner);

        await store.SetAsync("vk/token", "super-secret-value", CancellationToken.None);

        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("secret-tool", spec.FileName);
        Assert.Equal("super-secret-value", spec.StandardInput);
        Assert.True(spec.RedirectStandardInput);

        // The whole point of using stdin: the value must never appear in the argument list,
        // where it would leak through `ps` to every other user on the machine.
        Assert.DoesNotContain("super-secret-value", spec.Arguments);
        Assert.Equal(["store", "--label=BuildPort: vk/token", "service", "buildport", "account", "vk/token"], spec.Arguments);
    }

    [Fact]
    public async Task SetAsync_ToolFails_Throws()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "secret-tool: no such secret service.");
        var store = new SecretToolSecretStore(runner);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SetAsync("vk/token", "value", CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_RunsSecretToolClear()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(0);
        var store = new SecretToolSecretStore(runner);

        await store.DeleteAsync("vk/token", CancellationToken.None);

        var spec = Assert.Single(runner.Invocations);
        Assert.Equal("secret-tool", spec.FileName);
        Assert.Equal(["clear", "service", "buildport", "account", "vk/token"], spec.Arguments);
    }

    [Fact]
    public async Task DeleteAsync_ToolFails_Throws()
    {
        var runner = new FakeProcessRunner();
        runner.Enqueue(1, "secret-tool: no such secret service.");
        var store = new SecretToolSecretStore(runner);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.DeleteAsync("vk/token", CancellationToken.None));
    }
}
