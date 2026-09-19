using BuildPort.Core.Diagnostics;
using BuildPort.Core.Tools;

namespace BuildPort.Cli.Commands;

/// <summary>
/// `tools install [&lt;tool-id&gt;]`: downloads one named vendor tool, or - with no argument - every
/// tool that knows how to download itself on this OS. A tool with no automatic source for this OS
/// (RTGames' buildtool, VK Play's bstool - see <see cref="ToolRegistry"/>) is skipped rather than
/// attempted when no id was given, but still attempted (and reported with its manual-install hint)
/// when named explicitly. Needs no manifest - the tool cache is shared across every release.
/// </summary>
public sealed class ToolsInstallCommandHandler
{
    public async Task<int> RunAsync(IBuildPortLogger logger, IToolProvider tools, string? toolId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(tools);

        if (toolId is not null)
        {
            if (!ToolRegistry.All.ContainsKey(toolId))
            {
                var known = string.Join(", ", ToolRegistry.All.Keys.OrderBy(k => k, StringComparer.Ordinal));
                logger.Error($"Unknown tool id '{toolId}'. Known tools: {known}.");
                return ExitCodes.Error;
            }

            return await InstallOneAsync(logger, tools, toolId, cancellationToken).ConfigureAwait(false)
                ? ExitCodes.Success
                : ExitCodes.Error;
        }

        var osKey = CurrentOsKey();
        var downloadable = ToolRegistry.All.Values
            .Where(d => d.Sources.ContainsKey(osKey))
            .OrderBy(d => d.Id, StringComparer.Ordinal)
            .ToList();

        if (downloadable.Count == 0)
        {
            logger.Info($"No vendor tool has an automatic download for '{osKey}'. Pass a tool id to see its manual install instructions.");
            return ExitCodes.Success;
        }

        var allSucceeded = true;
        foreach (var definition in downloadable)
        {
            allSucceeded &= await InstallOneAsync(logger, tools, definition.Id, cancellationToken).ConfigureAwait(false);
        }

        return allSucceeded ? ExitCodes.Success : ExitCodes.Error;
    }

    private static async Task<bool> InstallOneAsync(
        IBuildPortLogger logger, IToolProvider tools, string toolId, CancellationToken cancellationToken)
    {
        try
        {
            var path = await tools.GetToolPathAsync(toolId, cancellationToken).ConfigureAwait(false);
            logger.Info($"'{toolId}' is ready at '{path}'.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or FileNotFoundException)
        {
            logger.Error($"Could not install '{toolId}': {ex.Message}");
            return false;
        }
    }

    private static string CurrentOsKey()
        => OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsLinux() ? "linux"
            : OperatingSystem.IsMacOS() ? "osx"
            : throw new PlatformNotSupportedException("BuildPort only knows vendor tool sources for Windows, Linux and macOS.");
}
