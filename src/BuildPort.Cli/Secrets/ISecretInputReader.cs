namespace BuildPort.Cli.Secrets;

/// <summary>
/// Reads one secret value from the operator - never from a command-line argument, which is why
/// no command in this CLI accepts a secret value as an <c>Argument</c>/<c>Option</c>: arguments
/// show up in the OS process list and in shell history, defeating the whole point of a secret
/// store. An abstraction so command handlers can be tested without a real console.
/// </summary>
public interface ISecretInputReader
{
    /// <returns>The value, or null if nothing was entered (empty input).</returns>
    Task<string?> ReadAsync(string prompt, CancellationToken cancellationToken);
}
