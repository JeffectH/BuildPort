namespace BuildPort.Core.Diagnostics;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Every line written here goes through the <see cref="SecretRedactor"/> first.
/// Implementations must never write a raw message to any sink.
/// </summary>
public interface IBuildPortLogger
{
    void Log(LogLevel level, string message);
}

public static class BuildPortLoggerExtensions
{
    public static void Debug(this IBuildPortLogger logger, string message) => logger.Log(LogLevel.Debug, message);

    public static void Info(this IBuildPortLogger logger, string message) => logger.Log(LogLevel.Info, message);

    public static void Warning(this IBuildPortLogger logger, string message) => logger.Log(LogLevel.Warning, message);

    public static void Error(this IBuildPortLogger logger, string message) => logger.Log(LogLevel.Error, message);
}
