using BuildPort.Cli.Composition;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Pipeline.Fakes;

namespace BuildPort.Core.Tests.Cli.Fakes;

/// <summary>
/// Builds a working <see cref="CliContext"/> over the same fakes <c>ReleaseExecutorTests</c> and
/// <c>PreflightRunnerTests</c> already use, so CLI command-handler tests exercise the real
/// Core pipeline (plan, preflight, execute) without ever touching a process, the network, or the
/// real OS keystore.
/// </summary>
public static class CliContextTestFactory
{
    public static CliContext Create(
        ReleaseManifest manifest,
        string rootDirectory,
        IReadOnlyList<ITarget> targets,
        RecordingLogger? logger = null,
        ISecretResolver? secrets = null,
        SecretRedactor? redactor = null,
        IArtifactValidator? artifactValidator = null)
    {
        var actualRedactor = redactor ?? new SecretRedactor();
        var actualLogger = logger ?? new RecordingLogger(actualRedactor);
        var actualSecrets = secrets ?? new NoOpSecretResolver();

        var artifactResolver = new ArtifactResolver(
            manifest, rootDirectory, rootDirectory, new ZipPackager(), actualLogger, new PassthroughFileNameTemplate());
        var preflight = new PreflightRunner(artifactResolver, artifactValidator ?? new FakeArtifactValidator());
        var processes = new FakeProcessRunner();
        var tools = new NoOpToolProvider();
        var executor = new ReleaseExecutor(preflight, actualSecrets, processes, tools, actualLogger, actualRedactor);

        return new CliContext
        {
            Manifest = manifest,
            ManifestPath = Path.Combine(rootDirectory, "release.yaml"),
            ManifestDirectory = rootDirectory,
            Logger = actualLogger,
            Redactor = actualRedactor,
            SecretStores = [],
            Secrets = actualSecrets,
            Processes = processes,
            Tools = tools,
            Artifacts = artifactResolver,
            Preflight = preflight,
            Executor = executor,
            Targets = targets,
            WorkDirectory = rootDirectory,
        };
    }

    private sealed class PassthroughFileNameTemplate : IFileNameTemplate
    {
        public string Render(string template) => template;
    }
}
