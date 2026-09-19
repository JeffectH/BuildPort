namespace BuildPort.Cli.Cli;

/// <summary>Small, pure conversions shared by the command-tree builders.</summary>
public static class CliArgumentHelpers
{
    /// <summary>
    /// An omitted <c>Option&lt;string[]&gt;</c> parses to an empty array, not null (verified against
    /// System.CommandLine 2.0.12) - but every Core API that takes a target-name filter (see
    /// <see cref="Core.Pipeline.PublishPlan.Build"/>) uses null to mean "no filter, every target".
    /// </summary>
    public static IReadOnlyList<string>? ToNullIfEmpty(string[]? values)
        => values is null || values.Length == 0 ? null : values;
}
