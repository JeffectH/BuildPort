namespace BuildPort.Core.Tests.Secrets;

/// <summary>
/// Sets an environment variable for the life of the scope and restores whatever was there before,
/// so tests that exercise environment-variable lookups don't leak state into tests that run after.
/// </summary>
public sealed class EnvironmentVariableScope : IDisposable
{
    private readonly string _name;
    private readonly string? _originalValue;

    private EnvironmentVariableScope(string name, string? originalValue)
    {
        _name = name;
        _originalValue = originalValue;
    }

    public static EnvironmentVariableScope Set(string name, string value)
    {
        var scope = new EnvironmentVariableScope(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
        return scope;
    }

    public void Dispose() => Environment.SetEnvironmentVariable(_name, _originalValue);
}
