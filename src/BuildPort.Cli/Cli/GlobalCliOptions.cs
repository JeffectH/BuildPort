using System.CommandLine;

namespace BuildPort.Cli.Cli;

/// <summary>
/// The three options every command accepts (<c>Recursive = true</c>). Kept as shared, named
/// instances rather than locals inside <see cref="CliApp"/> so tests can parse args with them
/// directly and assert what was parsed, without going through command execution at all.
/// </summary>
public static class GlobalCliOptions
{
    public static readonly Option<string> Manifest = new("--manifest")
    {
        Description = "Path to the release manifest.",
        DefaultValueFactory = _ => "release.yaml",
        Recursive = true,
    };

    public static readonly Option<bool> Verbose = new("--verbose")
    {
        Description = "Show debug-level log output.",
        Recursive = true,
    };

    public static readonly Option<bool> NoColor = new("--no-color")
    {
        Description = "Disable colored output. The NO_COLOR environment variable does the same.",
        Recursive = true,
    };
}
