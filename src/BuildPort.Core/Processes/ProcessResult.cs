namespace BuildPort.Core.Processes;

public sealed record ProcessResult(int ExitCode, IReadOnlyList<string> OutputLines)
{
    public bool Succeeded => ExitCode == 0;
}
