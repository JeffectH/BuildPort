namespace BuildPort.Core.Tools;

/// <summary>
/// Resolves external vendor tools. BuildPort ships none of them: a tool is either downloaded
/// from its official URL and verified against a pinned SHA-256, or pointed at by the user.
/// </summary>
public interface IToolProvider
{
    /// <summary>
    /// Returns the absolute path to the tool's executable, downloading it if needed.
    /// Throws when the tool is unavailable, with an actionable message.
    /// </summary>
    Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken);

    /// <summary>True when the tool is already on disk, so preflight can report without downloading.</summary>
    Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken);
}
