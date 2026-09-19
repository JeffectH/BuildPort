namespace BuildPort.Cli;

/// <summary>
/// Process exit codes the CLI returns. CI needs to tell these apart, so each meaning gets its own
/// number instead of collapsing everything non-zero into "1" - see AGENTS notes on `publish`.
/// </summary>
public static class ExitCodes
{
    /// <summary>Everything the command touched succeeded.</summary>
    public const int Success = 0;

    /// <summary>
    /// A usage or configuration problem: a bad argument combination, a manifest that failed to
    /// load or validate, a plan that could not be built, or an unexpected exception. Not specific
    /// to any target having run.
    /// </summary>
    public const int Error = 1;

    /// <summary>
    /// `publish` only: some targets succeeded and some did not. The targets that succeeded already
    /// shipped and cannot be rolled back - see <see cref="Core.Pipeline.ReleaseReport.IsPartial"/>.
    /// </summary>
    public const int PartialRelease = 2;

    /// <summary>
    /// Preflight found a blocking problem before anything was uploaded, so every target was
    /// skipped. Distinct from <see cref="PartialRelease"/> (nothing shipped at all) and from a
    /// release where every target was actually attempted and failed.
    /// </summary>
    public const int PreflightFailed = 3;
}
