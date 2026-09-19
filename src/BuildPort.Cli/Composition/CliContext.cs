using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tools;

namespace BuildPort.Cli.Composition;

/// <summary>
/// Every Core service one CLI invocation needs, already wired together. Built once by
/// <see cref="CompositionRootFactory"/> for a real run, or assembled by hand in tests so a command
/// handler can be exercised with fakes and never touch a process, a network call or the real OS
/// keystore. Command handlers only ever see this - never <see cref="CompositionRootFactory"/> -
/// which is what keeps them testable in isolation.
/// </summary>
public sealed class CliContext : IAsyncDisposable
{
    public required ReleaseManifest Manifest { get; init; }

    /// <summary>Absolute path to the manifest file that was loaded.</summary>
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

    /// <summary>Scratch directory handed to every <see cref="TargetContext"/> built outside <see cref="ReleaseExecutor"/>.</summary>
    public required string WorkDirectory { get; init; }

    /// <summary>Null when this context owns no disposable HTTP client (e.g. one built for tests).</summary>
    public HttpClient? HttpClient { get; init; }

    public ValueTask DisposeAsync()
    {
        HttpClient?.Dispose();
        return ValueTask.CompletedTask;
    }
}
