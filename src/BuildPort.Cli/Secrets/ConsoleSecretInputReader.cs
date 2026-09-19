using System.Text;

namespace BuildPort.Cli.Secrets;

/// <summary>
/// Reads a secret from the real console: character-by-character with no echo when attached to an
/// interactive terminal, or a single line from stdin when it is redirected (a CI step, a password
/// manager piping a value in). The prompt goes to stderr so stdout stays clean for anything a
/// caller might want to pipe.
/// </summary>
public sealed class ConsoleSecretInputReader : ISecretInputReader
{
    public Task<string?> ReadAsync(string prompt, CancellationToken cancellationToken)
    {
        Console.Error.Write(prompt);

        if (Console.IsInputRedirected)
        {
            // Piped input - there is nothing to mask, and Console.ReadKey throws
            // "Cannot read keys when either application does not have a console or when console
            // input has been redirected" if attempted here.
            var line = Console.In.ReadLine();
            Console.Error.WriteLine();
            return Task.FromResult(NullIfEmpty(line));
        }

        var builder = new StringBuilder();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (builder.Length > 0)
                {
                    builder.Length--;
                    Console.Error.Write("\b \b");
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                builder.Append(key.KeyChar);
                Console.Error.Write('*');
            }
        }

        Console.Error.WriteLine();
        return Task.FromResult(NullIfEmpty(builder.ToString()));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
