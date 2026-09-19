using BuildPort.Core.Diagnostics;

namespace BuildPort.Core.Tests.Fakes;

public sealed class RecordingLogger : IBuildPortLogger
{
    private readonly SecretRedactor? _redactor;

    public RecordingLogger(SecretRedactor? redactor = null) => _redactor = redactor;

    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IEnumerable<string> Messages => Entries.Select(entry => entry.Message);

    public string AllText => string.Join(Environment.NewLine, Messages);

    public void Log(LogLevel level, string message)
        => Entries.Add((level, _redactor is null ? message : _redactor.Redact(message)));
}
