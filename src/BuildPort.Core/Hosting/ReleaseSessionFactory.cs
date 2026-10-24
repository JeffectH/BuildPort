using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Interaction;
using BuildPort.Core.Manifest;
using BuildPort.Core.Pipeline;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tools;
using BuildPort.Core.Validation;

namespace BuildPort.Core.Hosting;

public sealed record ReleaseSessionOptions
{
    public required Func<SecretRedactor, IBuildPortLogger> CreateLogger { get; init; }

    /// <summary>
    /// Secrets resolved for "keystore:&lt;key&gt;" references from memory only, never persisted. Keyed by the part
    /// after "keystore:". They win over the native keystore, so a value typed for this run overrides a stored one.
    /// </summary>
    public IReadOnlyDictionary<string, string>? TransientSecrets { get; init; }

    public IUserPrompt Prompt { get; init; } = NonInteractivePrompt.Instance;

    public IReleaseProgress Progress { get; init; } = NullReleaseProgress.Instance;
}

public static class ReleaseSessionFactory
{
    public static ReleaseSession Open(string manifestPath, ReleaseSessionOptions options)
    {
        var fullManifestPath = Path.GetFullPath(manifestPath);
        var manifest = ManifestLoader.LoadFromFile(fullManifestPath);
        return ForManifest(manifest, fullManifestPath, options);
    }

    public static ReleaseSession ForManifest(ReleaseManifest manifest, string fullManifestPath, ReleaseSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);

        var manifestDirectory = ManifestDirectoryOf(fullManifestPath);
        var workDirectory = Path.Combine(manifestDirectory, ".buildport", "work");
        Directory.CreateDirectory(workDirectory);

        var redactor = new SecretRedactor();
        var logger = options.CreateLogger(redactor);

        var processes = new ProcessRunner(logger, redactor);
        var secretStores = SecretStoreFactory.CreateDefault(processes);
        if (options.TransientSecrets is { Count: > 0 } transientSecrets)
        {
            // Index 1: right after the environment store (CI override), before the native keystore.
            secretStores = [secretStores[0], new InMemorySecretStore(transientSecrets), .. secretStores.Skip(1)];
        }

        var secrets = new ChainedSecretResolver(secretStores, redactor);

        var httpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var tools = new ToolProvider(ToolRegistry.All, httpClient, logger, ToolCacheDirectory());

        var artifacts = new ArtifactResolver(
            manifest, manifestDirectory, workDirectory, new ZipPackager(), logger, FileNameTemplate.ForRelease(manifest));

        var artifactValidator = new ManifestArtifactValidator(new BuildValidator(logger), logger);
        var preflight = new PreflightRunner(artifacts, artifactValidator);
        var executor = new ReleaseExecutor(
            preflight, secrets, processes, tools, logger, redactor, options.Prompt, options.Progress, manifestDirectory);

        return new ReleaseSession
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
            Targets = CreateTargets(httpClient),
            WorkDirectory = workDirectory,
            ReportPath = DefaultReportPath(fullManifestPath),
            HttpClient = httpClient,
        };
    }

    public static IReadOnlyList<ITarget> CreateTargets(HttpClient httpClient) =>
    [
        new SteamTarget(),
        new VkTarget(),
        new RtGamesTarget(),
        new ExecTarget(),
        new SftpTarget(),
        new YandexDiskTarget(httpClient),
        new GoogleDriveTarget(),
    ];

    public static string DefaultReportPath(string manifestPath)
        => Path.Combine(ManifestDirectoryOf(Path.GetFullPath(manifestPath)), ".buildport", "last-release-report.json");

    public static string ToolCacheDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local
            ? local
            : Path.GetTempPath();
        return Path.Combine(root, "BuildPort", "tools");
    }

    private static string ManifestDirectoryOf(string fullManifestPath)
        => Path.GetDirectoryName(fullManifestPath) is { Length: > 0 } directory
            ? directory
            : Directory.GetCurrentDirectory();
}
