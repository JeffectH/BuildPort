using System.Text.RegularExpressions;

namespace BuildPort.Core.Targets.Steam;

public static partial class SteamCmdOutputAnalyzer
{
    public static SteamCmdOutcome Analyze(int exitCode, IReadOnlyList<string> outputLines)
    {
        string? buildId = null;
        string? errorDetail = null;

        foreach (var line in outputLines)
        {
            var errorMatch = ErrorLinePattern().Match(line);
            if (errorMatch.Success)
            {
                errorDetail ??= errorMatch.Groups[1].Value.Trim();
            }

            var buildIdMatch = BuildIdPattern().Match(line);
            if (buildIdMatch.Success)
            {
                buildId = buildIdMatch.Groups[1].Value;
            }
        }

        var succeeded = exitCode == 0 && errorDetail is null;
        return new SteamCmdOutcome(succeeded, buildId, errorDetail);
    }

    public static bool TryParseProgressPercent(string line, out int percent)
    {
        var match = ProgressPattern().Match(line);
        if (!match.Success)
        {
            percent = 0;
            return false;
        }

        return int.TryParse(match.Groups["pct"].Value, out percent);
    }

    [GeneratedRegex(@"ERROR!\s*(.+)", RegexOptions.IgnoreCase)]
    private static partial Regex ErrorLinePattern();

    [GeneratedRegex(@"Successfully finished AppID\s+\d+\s+build\s*\(BuildID\s*(\d+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex BuildIdPattern();

    [GeneratedRegex(@"[\d.]+MB\s*\((?<pct>\d{1,3})%\)")]
    private static partial Regex ProgressPattern();
}
