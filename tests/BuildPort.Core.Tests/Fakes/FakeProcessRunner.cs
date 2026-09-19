using BuildPort.Core.Processes;

namespace BuildPort.Core.Tests.Fakes;

/// <summary>Scripted stand-in for a vendor tool: replays output lines and records what was sent back.</summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Queue<Response> _responses = new();

    /// <summary>Every spec passed to <see cref="RunAsync"/>, in order.</summary>
    public List<ProcessSpec> Invocations { get; } = [];

    /// <summary>Lines the caller wrote back to stdin, in order. Used to assert Steam Guard handling.</summary>
    public List<string> StandardInputWrites { get; } = [];

    public void Enqueue(int exitCode, params string[] outputLines)
        => _responses.Enqueue(new Response(exitCode, outputLines));

    public async Task<ProcessResult> RunAsync(
        ProcessSpec spec,
        Func<string, CancellationToken, Task<string?>>? onLine,
        CancellationToken cancellationToken)
    {
        Invocations.Add(spec);

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException(
                $"FakeProcessRunner has no response queued for '{spec.FileName}'. Call Enqueue first.");
        }

        var response = _responses.Dequeue();

        foreach (var line in response.OutputLines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (onLine is null)
            {
                continue;
            }

            var reply = await onLine(line, cancellationToken);
            if (reply is not null)
            {
                StandardInputWrites.Add(reply);
            }
        }

        return new ProcessResult(response.ExitCode, response.OutputLines);
    }

    private sealed record Response(int ExitCode, IReadOnlyList<string> OutputLines);
}
