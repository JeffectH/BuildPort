using BuildPort.Cli.Cli;

namespace BuildPort.Cli;

/// <summary>
/// Thin entry point: wires Ctrl+C to a <see cref="CancellationToken"/> the whole pipeline honors,
/// then hands off to <see cref="CliApp"/>. No command logic lives here - see Commands/*Handler.cs.
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var cancellationSource = new CancellationTokenSource();
        var cancelRequested = 0;

        Console.CancelKeyPress += (_, e) =>
        {
            if (Interlocked.Exchange(ref cancelRequested, 1) == 0)
            {
                // First Ctrl+C: ask the pipeline to stop gracefully (remaining targets are
                // reported Skipped, not silently dropped) instead of killing the process outright.
                e.Cancel = true;
                cancellationSource.Cancel();
                Console.Error.WriteLine("Cancelling... press Ctrl+C again to exit immediately.");
            }
            else
            {
                // Second Ctrl+C: the user has already asked once and wants out now.
                e.Cancel = false;
            }
        };

        var rootCommand = CliApp.BuildRootCommand();
        var parseResult = rootCommand.Parse(args);
        return await parseResult.InvokeAsync(cancellationToken: cancellationSource.Token).ConfigureAwait(false);
    }
}
