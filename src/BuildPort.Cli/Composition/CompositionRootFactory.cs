using BuildPort.Cli.Diagnostics;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tools;
using BuildPort.Core.Validation;

namespace BuildPort.Cli.Composition;

/// <summary>
/// The single place a real BuildPort CLI invocation wires Core services together. Every decision
/// Core deliberately left to its host - which <see cref="ITarget"/> implementations exist, where
/// the tool cache and the zip working directory live - is made exactly once, here. No target,
/// secret or pipeline decision-making lives in this file: it only constructs and connects.
/// </summary>
public static class CompositionRootFactory
{
    /// <summary>Loads the manifest at <paramref name="manifestPath"/> and builds a full <see cref="CliContext"/> for it.</summary>
    /// <exception cref="FileNotFoundException">The manifest file does not exist.</exception>
    /// <exception cref="ManifestValidationException">The manifest exists but failed to validate.</exception>
    public static CliContext Build(
        string manifestPath, bool verbose, bool useColor, TextWriter? output = null, TextWriter? error = null)
    {
        var fullManifestPath = Path.GetFullPath(manifestPath);
        var manifest = ManifestLoader.LoadFromFile(fullManifestPath);
        return BuildForManifest(manifest, fullManifestPath, verbose, useColor, output, error);
    }

    public static CliContext BuildForManifest(
        ReleaseManifest manifest,
        string fullManifestPath,
        bool verbose,
        bool useColor,
        TextWriter? output = null,
        TextWriter? error = null)
    {
        var manifestDirectory = Path.GetDirectoryName(fullManifestPath) is { Length: > 0 } dir
            ? dir
            : Directory.GetCurrentDirectory();

        var workDirectory = Path.Combine(manifestDirectory, ".buildport", "work");
        Directory.CreateDirectory(workDirectory);

        var redactor = new SecretRedactor();
        var logger = new ConsoleLogger(redactor, verbose, useColor, output, error);

        var processes = new ProcessRunner(logger, redactor);
        var secretStores = SecretStoreFactory.CreateDefault(processes);
        var secrets = new ChainedSecretResolver(secretStores, redactor);

        var httpClient = new HttpClient();
        var tools = new ToolProvider(ToolRegistry.All, httpClient, logger, ToolCacheDirectory());

        var fileNameTemplate = FileNameTemplate.ForRelease(manifest);
        var artifacts = new ArtifactResolver(
            manifest, manifestDirectory, workDirectory, new ZipPackager(), logger, fileNameTemplate);

        var buildValidator = new BuildValidator(logger);
        var artifactValidator = new ManifestArtifactValidator(buildValidator, logger);

        var targets = BuildDefaultTargets(httpClient);

        var preflight = new PreflightRunner(artifacts, artifactValidator);
        var executor = new ReleaseExecutor(preflight, secrets, processes, tools, logger, redactor);

        return new CliContext
        {
            Manifest = manifest,
            ManifestPath = fullManifestPath,
            ManifestDirectory = manifestDirectory,
            Logger = logger,
            Redactor = redactor,
            SecretStores = secretStores,
            Secrets = secrets,
            Processes = processes,
            Tools = tools,
            Artifacts = artifacts,
            Preflight = preflight,
            Executor = executor,
            Targets = targets,
            WorkDirectory = workDirectory,
            HttpClient = httpClient,
        };
    }

    /// <summary>
    /// Builds a logger and the secret store chain without requiring a manifest - <c>secret set</c>
    /// stores an arbitrary key/value pair and needs nothing manifest-specific to do it.
    /// </summary>
    public static (ConsoleLogger Logger, SecretRedactor Redactor, IReadOnlyList<ISecretStore> Stores) BuildSecretStores(
        bool verbose, bool useColor, TextWriter? output = null, TextWriter? error = null)
    {
        var redactor = new SecretRedactor();
        var logger = new ConsoleLogger(redactor, verbose, useColor, output, error);
        var processes = new ProcessRunner(logger, redactor);
        var stores = SecretStoreFactory.CreateDefault(processes);
        return (logger, redactor, stores);
    }

    /// <summary>
    /// Builds a logger and an <see cref="IToolProvider"/> without requiring a manifest - the tool
    /// cache is shared across every release, so <c>tools install</c> needs nothing manifest-specific.
    /// </summary>
    public static (ConsoleLogger Logger, IToolProvider Tools, HttpClient HttpClient) BuildToolProvider(
        bool verbose, bool useColor, TextWriter? output = null, TextWriter? error = null)
    {
        var redactor = new SecretRedactor();
        var logger = new ConsoleLogger(redactor, verbose, useColor, output, error);
        var httpClient = new HttpClient();
        var tools = new ToolProvider(ToolRegistry.All, httpClient, logger, ToolCacheDirectory());
        return (logger, tools, httpClient);
    }

    /// <summary>Every <see cref="ITarget"/> implementation BuildPort currently ships.</summary>
    public static IReadOnlyList<ITarget> BuildDefaultTargets(HttpClient httpClient) =>
    [
        new ExecTarget(),
        new SftpTarget(),
        new YandexDiskTarget(httpClient),
        new GoogleDriveTarget(),
    ];

    private static string ToolCacheDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local
            ? local
            : Path.GetTempPath();
        return Path.Combine(root, "BuildPort", "tools");
    }
}
