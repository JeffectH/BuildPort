using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;

namespace BuildPort.Cli.Rendering;

/// <summary>
/// Turns an exception into a message a user can read: never a raw stack trace, unless
/// <c>--verbose</c> asked for one. Core's own validation exceptions already build a clean,
/// multi-error message (<see cref="Exception.Message"/>) - this only decides what to show for
/// everything else.
/// </summary>
public static class ErrorFormatting
{
    public static string Format(Exception exception, bool verbose)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            // These already carry a complete, user-facing message built by Core - see
            // ManifestValidationException.BuildMessage / PublishPlanException.BuildMessage.
            ManifestValidationException or PublishPlanException => exception.Message,

            FileNotFoundException or DirectoryNotFoundException or FormatException => exception.Message,

            OperationCanceledException => "Cancelled by the user.",

            _ => verbose
                ? exception.ToString()
                : $"{exception.GetType().Name}: {exception.Message}",
        };
    }
}
