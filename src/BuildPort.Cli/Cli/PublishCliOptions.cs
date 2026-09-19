using System.CommandLine;
using BuildPort.Cli.Commands;

namespace BuildPort.Cli.Cli;

/// <summary>
/// `publish`'s own options, plus the pure mapping from a parsed command line to
/// <see cref="PublishOptions"/>. Splitting that mapping out of <see cref="CliApp"/> is what makes
/// "does --target repeated, --dry-run, --retry-failed and the defaults parse correctly" testable
/// without executing anything - see the Cli tests.
/// </summary>
public static class PublishCliOptions
{
    public static readonly Option<bool> DryRun = new("--dry-run")
    {
        Description = "Build the plan, run preflight, print exactly what would happen - publish nothing.",
    };

    public static readonly Option<string[]> Target = new("--target")
    {
        Description = "Only run this target (repeatable). Default: every target in the manifest.",
    };

    public static readonly Option<bool> RetryFailed = new("--retry-failed")
    {
        Description = "Only run targets that did not succeed in the last saved report.",
    };

    public static readonly Option<string?> Report = new("--report")
    {
        Description = "Where to save the JSON release report. Default: next to the manifest.",
    };

    public static Command BuildCommand()
    {
        var command = new Command("publish", "Publish a release to every configured target.");
        command.Options.Add(DryRun);
        command.Options.Add(Target);
        command.Options.Add(RetryFailed);
        command.Options.Add(Report);
        return command;
    }

    public static PublishOptions ToPublishOptions(ParseResult parseResult) => new()
    {
        DryRun = parseResult.GetValue(DryRun),
        Targets = CliArgumentHelpers.ToNullIfEmpty(parseResult.GetValue(Target)),
        RetryFailed = parseResult.GetValue(RetryFailed),
        ReportPath = parseResult.GetValue(Report),
    };
}
