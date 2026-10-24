using System.ComponentModel;
using System.Diagnostics;

namespace BuildPort.Core.Targets.Steam;

public sealed class SteamStaleProcessTerminator : ISteamStaleProcessTerminator
{
    public IReadOnlyList<int> TerminateMatching(string executablePath)
    {
        string normalizedTarget;
        try
        {
            normalizedTarget = Path.GetFullPath(executablePath);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return [];
        }

        var killed = new List<int>();

        foreach (var process in Process.GetProcessesByName("steamcmd"))
        {
            using (process)
            {
                string? processPath;
                try
                {
                    processPath = process.MainModule?.FileName;
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    continue;
                }

                if (processPath is null
                    || !string.Equals(Path.GetFullPath(processPath), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    process.Kill(entireProcessTree: true);
                    killed.Add(process.Id);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                }
            }
        }

        return killed;
    }
}
