using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading.Channels;
using BuildPort.Core.Diagnostics;

namespace BuildPort.Core.Processes;

/// <summary>
/// Runs external vendor tools via <see cref="Process"/>. Every vendor tool BuildPort drives
/// (steamcmd, buildtool, bstool) accepts secrets as command-line arguments, so the command
/// text is logged only through <see cref="SecretRedactor.Redact"/> - never raw.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private readonly IBuildPortLogger _logger;
    private readonly SecretRedactor _redactor;

    public ProcessRunner(IBuildPortLogger logger, SecretRedactor redactor)
    {
        _logger = logger;
        _redactor = redactor;
    }

    public async Task<ProcessResult> RunAsync(
        ProcessSpec spec,
        Func<string, CancellationToken, Task<string?>>? onLine,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var startInfo = BuildStartInfo(spec);

        var commandText = _redactor.Redact(FormatCommand(spec));
        _logger.Info(spec.WorkingDirectory is null
            ? $"Running: {commandText}"
            : $"Running: {commandText} (cwd: {spec.WorkingDirectory})");

        using var process = new Process { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to start '{spec.FileName}' in working directory " +
                $"'{(string.IsNullOrEmpty(startInfo.WorkingDirectory) ? Environment.CurrentDirectory : startInfo.WorkingDirectory)}': " +
                $"{ex.Message}. Check that the file exists at that path and is executable.", ex);
        }

        // Killing the tree is registered before any awaits below so a cancellation that arrives
        // mid-download-of-output still reaches the process, instead of only being observed after
        // the (possibly very long-running, e.g. a 15-50 minute VK Play assembly) tool exits on its own.
        using var killRegistration = cancellationToken.Register(() => KillTree(process));

        try
        {
            if (spec.StandardInput is not null)
            {
                // Written once, immediately, then stdin is closed - this is how a value is kept out
                // of the process's argument list (and hence out of the OS process table) while still
                // reaching the tool. Interactive prompts (Steam Guard) are a different path, below.
                process.StandardInput.NewLine = "\n";
                await process.StandardInput.WriteLineAsync(spec.StandardInput);
                await process.StandardInput.FlushAsync();
                process.StandardInput.Close();
            }
            else if (startInfo.RedirectStandardInput)
            {
                process.StandardInput.NewLine = "\n";
            }

            var channel = Channel.CreateUnbounded<string>();

            var stdoutPump = PumpAsync(process.StandardOutput, channel.Writer, cancellationToken);
            var stderrPump = PumpAsync(process.StandardError, channel.Writer, cancellationToken);
            var pumpsDone = CompleteWhenBothFinishAsync(stdoutPump, stderrPump, channel.Writer);

            var outputLines = new List<string>();
            var consume = ConsumeAsync(channel.Reader, process, spec, onLine, outputLines, _logger, _redactor, cancellationToken);

            await Task.WhenAll(pumpsDone, consume);
            await process.WaitForExitAsync(cancellationToken);

            return new ProcessResult(process.ExitCode, outputLines);
        }
        catch (OperationCanceledException)
        {
            KillTree(process);
            // Wait for the real exit with a fresh token: the caller's token is already cancelled,
            // and callers must be able to rely on the process being gone once this method returns.
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }

    private static ProcessStartInfo BuildStartInfo(ProcessSpec spec)
    {
        // RedirectStandardInput is exactly the caller's own signal that the tool prompts on stdin
        // (see ProcessSpec.RedirectStandardInput); StandardInput being set implies the same need.
        // Absent either, stdin is left connected to nothing, matching a tool that never reads it.
        var redirectStandardInput = spec.RedirectStandardInput || spec.StandardInput is not null;

        var startInfo = new ProcessStartInfo
        {
            FileName = spec.FileName,
            WorkingDirectory = spec.WorkingDirectory ?? string.Empty,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectStandardInput,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (redirectStandardInput)
        {
            startInfo.StandardInputEncoding = Encoding.UTF8;
        }

        foreach (var argument in spec.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Applied after ProcessStartInfo.Environment is populated with the inherited block above,
        // so these overlay rather than replace it.
        foreach (var (key, value) in spec.Environment)
        {
            startInfo.Environment[key] = value;
        }

        return startInfo;
    }

    private static string FormatCommand(ProcessSpec spec)
    {
        if (spec.Arguments.Count == 0)
        {
            return spec.FileName;
        }

        var arguments = string.Join(' ', spec.Arguments.Select(argument =>
            argument.Contains(' ') ? $"\"{argument}\"" : argument));
        return $"{spec.FileName} {arguments}";
    }

    private static async Task PumpAsync(TextReader reader, ChannelWriter<string> writer, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                return;
            }

            await writer.WriteAsync(line, cancellationToken);
        }
    }

    private static async Task CompleteWhenBothFinishAsync(Task first, Task second, ChannelWriter<string> writer)
    {
        try
        {
            await Task.WhenAll(first, second);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    /// <summary>
    /// Single serial consumer for both streams: it redacts and records every line, and it is also
    /// the only writer of interactive replies back to stdin, so replies from a fast stdout and a
    /// fast stderr line can never interleave into a garbled write.
    /// </summary>
    private static async Task ConsumeAsync(
        ChannelReader<string> reader,
        Process process,
        ProcessSpec spec,
        Func<string, CancellationToken, Task<string?>>? onLine,
        List<string> outputLines,
        IBuildPortLogger logger,
        SecretRedactor redactor,
        CancellationToken cancellationToken)
    {
        await foreach (var rawLine in reader.ReadAllAsync(cancellationToken))
        {
            var redactedLine = redactor.Redact(rawLine);
            logger.Info(redactedLine);
            outputLines.Add(redactedLine);

            if (onLine is null)
            {
                continue;
            }

            // onLine sees the raw line: matching a Steam Guard prompt must not depend on whether
            // the prompt text happens to contain a registered secret.
            var reply = await onLine(rawLine, cancellationToken);
            if (string.IsNullOrEmpty(reply))
            {
                continue;
            }

            if (!spec.RedirectStandardInput && spec.StandardInput is null)
            {
                throw new InvalidOperationException(
                    "onLine returned a reply to send to stdin, but ProcessSpec.RedirectStandardInput " +
                    "was not set, so stdin was never redirected for this process.");
            }

            await process.StandardInput.WriteLineAsync(reply);
            await process.StandardInput.FlushAsync();
        }
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited between the HasExited check and Kill() itself - already gone,
            // which is the outcome we wanted, so there is nothing left to do.
        }
    }
}
