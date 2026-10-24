using BuildPort.Core.Diagnostics;
using BuildPort.Core.Hosting;
using BuildPort.Core.Tools;

namespace BuildPort.Gui.Services;

public sealed record ToolInstallResult(string ExecutablePath, string? Warning);

/// <summary>Downloads a vendor tool into a folder the user picked.</summary>
public interface IToolInstaller
{
    /// <summary>
    /// Installs into <c>&lt;parentDirectory&gt;\&lt;toolId&gt;</c> (a subfolder, so nothing already in the picked
    /// folder is overwritten) and returns the executable's path.
    /// </summary>
    Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken);
}

public sealed class ToolInstaller : IToolInstaller
{
    public async Task<ToolInstallResult> InstallAsync(string toolId, string parentDirectory, CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        var logger = new GuiBuildPortLogger(new SecretRedactor());
        string? warning = null;
        logger.LineLogged += (level, text) =>
        {
            if (level == LogLevel.Warning)
            {
                warning = text;
            }
        };

        var provider = new ToolProvider(ToolRegistry.All, httpClient, logger, ReleaseSessionFactory.ToolCacheDirectory());
        var path = await provider
            .InstallToAsync(toolId, Path.Combine(parentDirectory, toolId), cancellationToken)
            .ConfigureAwait(false);

        return new ToolInstallResult(path, warning);
    }
}
