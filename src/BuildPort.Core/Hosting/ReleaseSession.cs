using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tools;

namespace BuildPort.Core.Hosting;

public sealed class ReleaseSession : IAsyncDisposable
{
    public required ReleaseManifest Manifest { get; init; }

    public required string ManifestPath { get; init; }

    public required string ManifestDirectory { get; init; }

    public required IBuildPortLogger Logger { get; init; }

    public required SecretRedactor Redactor { get; init; }

    public required IReadOnlyList<ISecretStore> SecretStores { get; init; }

    public required ISecretResolver Secrets { get; init; }

    public required IProcessRunner Processes { get; init; }

    public required IToolProvider Tools { get; init; }

    public required ArtifactResolver Artifacts { get; init; }

    public required PreflightRunner Preflight { get; init; }

    public required ReleaseExecutor Executor { get; init; }

    public required IReadOnlyList<ITarget> Targets { get; init; }

    public required string WorkDirectory { get; init; }

    public required string ReportPath { get; init; }

    public HttpClient? HttpClient { get; init; }

    public ValueTask DisposeAsync()
    {
        HttpClient?.Dispose();
        return ValueTask.CompletedTask;
    }
}
