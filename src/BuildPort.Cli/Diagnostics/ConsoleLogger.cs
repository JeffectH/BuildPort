using BuildPort.Core.Diagnostics;

namespace BuildPort.Cli.Diagnostics;

/// <summary>
/// Terminal <see cref="IBuildPortLogger"/>. Every message is redacted before it reaches a writer -
/// no exception, per the interface's own contract - and Debug is dropped unless verbose logging
/// was asked for. Output/error writers are injectable so tests can capture what would otherwise go
/// to the real console (see the "logger never prints a secret" test).
/// </summary>
public sealed class ConsoleLogger : IBuildPortLogger
{
    private readonly SecretRedactor _redactor;
    private readonly bool _verbose;
    private readonly bool _useColor;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly object _consoleColorLock = new();

    public ConsoleLogger(
        SecretRedactor redactor,
        bool verbose,
        bool useColor,
        TextWriter? output = null,
        TextWriter? error = null)
    {
        _redactor = redactor;
        _verbose = verbose;
        _useColor = useColor;
        _output = output ?? Console.Out;
        _error = error ?? Console.Error;
    }

    public void Log(LogLevel level, string message)
    {
        if (level == LogLevel.Debug && !_verbose)
        {
            return;
        }

        var redacted = _redactor.Redact(message);
        var line = $"[{LevelLabel(level)}] {redacted}";
        var writer = level == LogLevel.Error ? _error : _output;

        if (!_useColor)
        {
            writer.WriteLine(line);
            return;
        }

        // Console.ForegroundColor is a single, process-wide value shared by every caller - two
        // log lines racing on different threads could otherwise interleave their color changes
        // and paint the wrong line the wrong color, so the color swap and the write are one
        // critical section.
        lock (_consoleColorLock)
        {
            var previous = Console.ForegroundColor;
            Console.ForegroundColor = LevelColor(level);
            try
            {
                writer.WriteLine(line);
            }
            finally
            {
                Console.ForegroundColor = previous;
            }
        }
    }

    private static string LevelLabel(LogLevel level) => level switch
    {
        LogLevel.Debug => "DEBUG",
        LogLevel.Info => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        _ => level.ToString().ToUpperInvariant(),
    };

    private static ConsoleColor LevelColor(LogLevel level) => level switch
    {
        LogLevel.Debug => ConsoleColor.DarkGray,
        LogLevel.Info => ConsoleColor.Gray,
        LogLevel.Warning => ConsoleColor.Yellow,
        LogLevel.Error => ConsoleColor.Red,
        _ => ConsoleColor.Gray,
    };

    /// <summary>
    /// Whether color should be used: off when the user passed <c>--no-color</c>, and off when the
    /// <c>NO_COLOR</c> environment variable is set at all (https://no-color.org - presence, not
    /// value, is what matters by convention).
    /// </summary>
    public static bool ShouldUseColor(bool noColorFlag)
        => !noColorFlag && Environment.GetEnvironmentVariable("NO_COLOR") is null;
}
