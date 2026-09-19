using BuildPort.Core.Tools;

namespace BuildPort.Core.Tests.Pipeline.Fakes;

/// <summary>No target in these pipeline tests launches a real vendor tool.</summary>
public sealed class NoOpToolProvider : IToolProvider
{
    public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
        => Task.FromResult(toolId);

    public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
        => Task.FromResult(true);
}
