using BuildPort.Core.Diagnostics;

namespace BuildPort.Gui.Services;

public sealed class GuiBuildPortLogger : IBuildPortLogger
{
    private readonly SecretRedactor _redactor;

    public GuiBuildPortLogger(SecretRedactor redactor) => _redactor = redactor;

    public event Action<LogLevel, string>? LineLogged;

    public void Log(LogLevel level, string message) => LineLogged?.Invoke(level, _redactor.Redact(message));
}
