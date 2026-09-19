namespace BuildPort.Cli.Commands;

/// <summary>Already-parsed options for `publish` - independent of System.CommandLine so tests can build one directly.</summary>
public sealed record PublishOptions
{
    public required bool DryRun { get; init; }

    /// <summary>Null means every target in the manifest.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    public required bool RetryFailed { get; init; }

    /// <summary>Null means the default path next to the manifest - see <see cref="PublishCommandHandler.DefaultReportPath"/>.</summary>
    public string? ReportPath { get; init; }
}
