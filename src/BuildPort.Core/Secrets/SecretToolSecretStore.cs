using BuildPort.Core.Processes;

namespace BuildPort.Core.Secrets;

/// <summary>
/// Linux keystore backed by the <c>secret-tool</c> command-line front end for the session keyring
/// (libsecret). Goes through <see cref="IProcessRunner"/> like every other external tool BuildPort
/// shells out to, so it can be driven by fakes in tests.
/// </summary>
public sealed class SecretToolSecretStore : ISecretStore
{
    private const string Service = "buildport";

    private readonly IProcessRunner _processRunner;

    public SecretToolSecretStore(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public string Name => "secret-tool";

    public bool IsAvailable => OperatingSystem.IsLinux();

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        var spec = new ProcessSpec
        {
            FileName = "secret-tool",
            Arguments = ["lookup", "service", Service, "account", key],
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (!result.Succeeded)
        {
            return null;
        }

        var value = string.Join(Environment.NewLine, result.OutputLines);
        return value.Length == 0 ? null : value;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        // The value goes over stdin, not as an argument, so it never shows up in `ps` output for
        // this or any other user on the machine.
        var spec = new ProcessSpec
        {
            FileName = "secret-tool",
            Arguments = ["store", $"--label=BuildPort: {key}", "service", Service, "account", key],
            RedirectStandardInput = true,
            StandardInput = value,
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"'secret-tool store' failed for secret '{key}' (exit code {result.ExitCode}). " +
                "Check that a Secret Service provider (e.g. gnome-keyring) is running for this session.");
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var spec = new ProcessSpec
        {
            FileName = "secret-tool",
            Arguments = ["clear", "service", Service, "account", key],
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"'secret-tool clear' failed for secret '{key}' (exit code {result.ExitCode}). " +
                "Check that a Secret Service provider (e.g. gnome-keyring) is running for this session.");
        }
    }
}
