using BuildPort.Cli.Composition;
using BuildPort.Cli.Diagnostics;
using BuildPort.Cli.Rendering;

namespace BuildPort.Cli.Cli;

/// <summary>
/// Shared exception boundary every command action goes through. A command handler already turns
/// every expected problem (a bad manifest, a failed plan, a missing report) into a clean message
/// and a return code; this only exists to catch what a handler did not expect (a bug, an
/// unforeseen I/O failure) and still avoid printing a raw stack trace to the user, exactly the
/// same rule <see cref="ErrorFormatting"/> already applies everywhere else.
/// </summary>
public static class CommandRunner
{
    /// <summary>Loads the manifest, builds a <see cref="CliContext"/>, runs <paramref name="body"/>, then disposes it.</summary>
    public static async Task<int> RunWithManifestAsync(
        string manifestPath,
        bool verbose,
        bool noColor,
        Func<CliContext, CancellationToken, Task<int>> body,
        CancellationToken cancellationToken)
    {
        var useColor = ConsoleLogger.ShouldUseColor(noColor);
        CliContext? context = null;
        try
        {
            context = CompositionRootFactory.Build(manifestPath, verbose, useColor);
            return await body(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            PrintTopLevelError(ex, verbose);
            return ExitCodes.Error;
        }
        finally
        {
            if (context is not null)
            {
                await context.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Runs a command that needs no manifest (`secret set`, `tools install`), applying the same exception boundary.</summary>
    public static async Task<int> RunSafelyAsync(
        bool verbose, Func<CancellationToken, Task<int>> body, CancellationToken cancellationToken)
    {
        try
        {
            return await body(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            PrintTopLevelError(ex, verbose);
            return ExitCodes.Error;
        }
    }

    private static void PrintTopLevelError(Exception exception, bool verbose)
    {
        // No logger is guaranteed to exist yet at this boundary (a manifest can fail to load
        // before CompositionRootFactory ever builds one) - write directly to stderr instead.
        Console.Error.WriteLine($"[ERROR] {ErrorFormatting.Format(exception, verbose)}");
    }
}
