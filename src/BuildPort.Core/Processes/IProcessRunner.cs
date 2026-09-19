namespace BuildPort.Core.Processes;

/// <summary>
/// The only way BuildPort starts an external tool. Targets depend on this interface so that
/// tests can drive them with scripted output instead of real vendor binaries.
/// </summary>
public interface IProcessRunner
{
    /// <param name="onLine">
    /// Called for every stdout/stderr line as it arrives. Return a string to write to the
    /// tool's stdin (a Steam Guard code), or null to write nothing.
    /// </param>
    Task<ProcessResult> RunAsync(
        ProcessSpec spec,
        Func<string, CancellationToken, Task<string?>>? onLine,
        CancellationToken cancellationToken);
}
