using BuildPort.Core.Processes;

namespace BuildPort.Core.Secrets;

/// <summary>
/// macOS keystore backed by the <c>security</c> command-line tool, scoped to a single generic
/// password item named "BuildPort" per account (key). Goes through <see cref="IProcessRunner"/>
/// like every other external tool BuildPort shells out to, so it can be driven by fakes in tests.
/// </summary>
public sealed class KeychainSecretStore : ISecretStore
{
    private const string Service = "BuildPort";

    private readonly IProcessRunner _processRunner;

    public KeychainSecretStore(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public string Name => "keychain";

    public bool IsAvailable => OperatingSystem.IsMacOS();

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        var spec = new ProcessSpec
        {
            FileName = "security",
            Arguments = ["find-generic-password", "-s", Service, "-a", key, "-w"],
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (result.Succeeded)
        {
            return string.Join(Environment.NewLine, result.OutputLines);
        }

        var output = string.Join(Environment.NewLine, result.OutputLines);
        if (output.Contains("could not be found", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        throw new InvalidOperationException(
            $"'security find-generic-password' failed for secret '{key}' (exit code {result.ExitCode}). " +
            "Check that the macOS Keychain is unlocked and accessible for this session.");
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        // The value is passed as a command-line argument because that is the only interface the
        // `security` tool offers for add-generic-password. It is therefore visible for the life of
        // the process to anything that can list process arguments on this machine (e.g. `ps`) -
        // a known limitation of the tool, not an oversight here.
        var spec = new ProcessSpec
        {
            FileName = "security",
            Arguments = ["add-generic-password", "-U", "-s", Service, "-a", key, "-w", value],
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"'security add-generic-password' failed for secret '{key}' (exit code {result.ExitCode}). " +
                "Check that the macOS Keychain is unlocked and accessible for this session.");
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var spec = new ProcessSpec
        {
            FileName = "security",
            Arguments = ["delete-generic-password", "-s", Service, "-a", key],
        };

        var result = await _processRunner.RunAsync(spec, onLine: null, cancellationToken);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"'security delete-generic-password' failed for secret '{key}' (exit code {result.ExitCode}). " +
                "Check that the macOS Keychain is unlocked and accessible for this session.");
        }
    }
}
