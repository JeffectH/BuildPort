using BuildPort.Cli;
using BuildPort.Cli.Commands;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Cli.Fakes;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tests.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Cli;

public sealed class SecretListCommandHandlerTests : IDisposable
{
    private const string SecretValue = "sk-live-do-not-print-this-value";
    private readonly string _root;

    public SecretListCommandHandlerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "BuildPortCliTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_KeyResolvesToARealValue_NeverPrintsTheValueItself()
    {
        var target = new TargetDefinition
        {
            Type = "sftp",
            Name = "server",
            Settings = new Dictionary<string, object?>
            {
                ["token"] = "keystore:buildport/example/token",
            },
        };

        var manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [target],
        };

        var stubStore = new StubSecretStore(
            "dpapi", isAvailable: true, new Dictionary<string, string> { ["buildport/example/token"] = SecretValue });
        var redactor = new Core.Diagnostics.SecretRedactor();
        var resolver = new ChainedSecretResolver([stubStore], redactor);
        var logger = new RecordingLogger(redactor);

        var context = CliContextTestFactory.Create(
            manifest, _root, targets: [], logger: logger, secrets: resolver, redactor: redactor);
        // SecretListCommandHandler reads SecretStores directly (for "where was it found"), not through the resolver.
        context = ReplaceSecretStores(context, [stubStore]);

        var exitCode = await new SecretListCommandHandler().RunAsync(context, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        var allOutput = logger.AllText;
        Assert.DoesNotContain(SecretValue, allOutput, StringComparison.Ordinal);
        Assert.Contains("keystore:buildport/example/token", allOutput, StringComparison.Ordinal);
        Assert.Contains("dpapi", allOutput, StringComparison.Ordinal);
        Assert.Contains("BUILDPORT_EXAMPLE_TOKEN", allOutput, StringComparison.Ordinal); // CI override var name
    }

    [Fact]
    public async Task RunAsync_KeyNotResolvable_ReportsNotSet_StillNoValue()
    {
        var target = new TargetDefinition
        {
            Type = "sftp",
            Name = "server",
            Settings = new Dictionary<string, object?> { ["token"] = "env:BUILDPORT_MISSING_TOKEN" },
        };

        var manifest = new ReleaseManifest
        {
            Version = "1.0.0",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [target],
        };

        var redactor = new Core.Diagnostics.SecretRedactor();
        var logger = new RecordingLogger(redactor);
        var resolver = new ChainedSecretResolver([], redactor);
        var context = CliContextTestFactory.Create(manifest, _root, targets: [], logger: logger, secrets: resolver, redactor: redactor);
        context = ReplaceSecretStores(context, []);

        var exitCode = await new SecretListCommandHandler().RunAsync(context, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("not set", logger.AllText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("env:BUILDPORT_MISSING_TOKEN", logger.AllText, StringComparison.Ordinal);
    }

    /// <summary>
    /// <see cref="CliContextTestFactory.Create"/> always passes an empty store list (it exists for
    /// pipeline-focused tests that never need one) - these tests need real stores for "where was it
    /// found", so this rebuilds the record with the ones actually configured.
    /// </summary>
    private static BuildPort.Cli.Composition.CliContext ReplaceSecretStores(
        BuildPort.Cli.Composition.CliContext context, IReadOnlyList<ISecretStore> stores) => new()
    {
        Manifest = context.Manifest,
        ManifestPath = context.ManifestPath,
        ManifestDirectory = context.ManifestDirectory,
        Logger = context.Logger,
        Redactor = context.Redactor,
        SecretStores = stores,
        Secrets = context.Secrets,
        Processes = context.Processes,
        Tools = context.Tools,
        Artifacts = context.Artifacts,
        Preflight = context.Preflight,
        Executor = context.Executor,
        Targets = context.Targets,
        WorkDirectory = context.WorkDirectory,
    };
}
