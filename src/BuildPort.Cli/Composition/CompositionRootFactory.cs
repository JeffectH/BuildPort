using BuildPort.Cli.Diagnostics;
using BuildPort.Cli.Secrets;
using BuildPort.Core.Hosting;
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
        var options = new ReleaseSessionOptions
        {
            CreateLogger = redactor => new ConsoleLogger(redactor, verbose, useColor, output, error),
            Prompt = new ConsoleUserPrompt(new ConsoleSecretInputReader()),
        };

        var session = ReleaseSessionFactory.ForManifest(manifest, fullManifestPath, options);

        return new CliContext
        {
            Manifest = session.Manifest,
            ManifestPath = session.ManifestPath,
            ManifestDirectory = session.ManifestDirectory,
            Logger = session.Logger,
            Redactor = session.Redactor,
            SecretStores = session.SecretStores,
            Secrets = session.Secrets,
            Processes = session.Processes,
            Tools = session.Tools,
            Artifacts = session.Artifacts,
            Preflight = session.Preflight,
            Executor = session.Executor,
            Targets = session.Targets,
            WorkDirectory = session.WorkDirectory,
            HttpClient = session.HttpClient,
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

    public static IReadOnlyList<ITarget> BuildDefaultTargets(HttpClient httpClient)
        => ReleaseSessionFactory.CreateTargets(httpClient);

    private static string ToolCacheDirectory() => ReleaseSessionFactory.ToolCacheDirectory();
}
