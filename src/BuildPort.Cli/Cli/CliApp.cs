using System.CommandLine;
using BuildPort.Cli.Commands;
using BuildPort.Cli.Composition;
using BuildPort.Cli.Diagnostics;
using BuildPort.Cli.Secrets;

namespace BuildPort.Cli.Cli;

/// <summary>
/// Builds the System.CommandLine command tree and wires each command to its handler class. This
/// file only parses arguments and dispatches - every decision (what a command actually does) lives
/// in <c>Commands/*Handler.cs</c>, each of which is a plain class taking already-typed parameters
/// so it can be unit tested without going through argument parsing at all. The option objects
/// themselves live in the <c>*CliOptions</c> classes next to this file, for the same reason.
/// </summary>
public static class CliApp
{
    public static RootCommand BuildRootCommand()
    {
        var root = new RootCommand("BuildPort - one manifest, one command, every store.");
        root.Options.Add(GlobalCliOptions.Manifest);
        root.Options.Add(GlobalCliOptions.Verbose);
        root.Options.Add(GlobalCliOptions.NoColor);

        root.Subcommands.Add(BuildPublishCommand());
        root.Subcommands.Add(BuildValidateCommand());
        root.Subcommands.Add(BuildLoginCommand());
        root.Subcommands.Add(BuildSecretCommand());
        root.Subcommands.Add(BuildDoctorCommand());
        root.Subcommands.Add(BuildToolsCommand());

        return root;
    }

    private static Command BuildPublishCommand()
    {
        var command = PublishCliOptions.BuildCommand();

        command.SetAction((parseResult, cancellationToken) =>
        {
            var manifestPath = parseResult.GetValue(GlobalCliOptions.Manifest)!;
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var options = PublishCliOptions.ToPublishOptions(parseResult);

            return CommandRunner.RunWithManifestAsync(
                manifestPath, verbose, noColor,
                (context, ct) => new PublishCommandHandler().RunAsync(context, options, ct),
                cancellationToken);
        });

        return command;
    }

    private static Command BuildValidateCommand()
    {
        var targetOption = new Option<string[]>("--target")
        {
            Description = "Only check this target (repeatable). Default: every target in the manifest.",
        };

        var command = new Command("validate", "Load the manifest and run preflight for every target. Publishes nothing.");
        command.Options.Add(targetOption);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var manifestPath = parseResult.GetValue(GlobalCliOptions.Manifest)!;
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var targets = CliArgumentHelpers.ToNullIfEmpty(parseResult.GetValue(targetOption));

            return CommandRunner.RunWithManifestAsync(
                manifestPath, verbose, noColor,
                (context, ct) => new ValidateCommandHandler().RunAsync(context, targets, ct),
                cancellationToken);
        });

        return command;
    }

    private static Command BuildLoginCommand()
    {
        var targetNameArgument = new Argument<string>("target-name")
        {
            Description = "Name of the target to store credentials for, as it appears in the manifest.",
        };

        var command = new Command("login", "Interactively store the keystore secrets one target needs.");
        command.Arguments.Add(targetNameArgument);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var manifestPath = parseResult.GetValue(GlobalCliOptions.Manifest)!;
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var targetName = parseResult.GetValue(targetNameArgument)!;

            return CommandRunner.RunWithManifestAsync(
                manifestPath, verbose, noColor,
                (context, ct) => new LoginCommandHandler(new ConsoleSecretInputReader()).RunAsync(context, targetName, ct),
                cancellationToken);
        });

        return command;
    }

    private static Command BuildSecretCommand()
    {
        var keyArgument = new Argument<string>("key")
        {
            Description = "Keystore key to store, e.g. 'buildport/vk/token'.",
        };

        var setCommand = new Command("set", "Store one secret value in the OS keystore.");
        setCommand.Arguments.Add(keyArgument);
        setCommand.SetAction((parseResult, cancellationToken) =>
        {
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var key = parseResult.GetValue(keyArgument)!;

            return CommandRunner.RunSafelyAsync(verbose, async ct =>
            {
                var (logger, _, stores) = CompositionRootFactory.BuildSecretStores(
                    verbose, ConsoleLogger.ShouldUseColor(noColor));
                return await new SecretSetCommandHandler(new ConsoleSecretInputReader())
                    .RunAsync(logger, stores, key, ct)
                    .ConfigureAwait(false);
            }, cancellationToken);
        });

        var listCommand = new Command("list", "List secret keys the manifest references, and where each is found. Never prints values.");
        listCommand.SetAction((parseResult, cancellationToken) =>
        {
            var manifestPath = parseResult.GetValue(GlobalCliOptions.Manifest)!;
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);

            return CommandRunner.RunWithManifestAsync(
                manifestPath, verbose, noColor,
                (context, ct) => new SecretListCommandHandler().RunAsync(context, ct),
                cancellationToken);
        });

        var command = new Command("secret", "Manage secrets used by the manifest's targets.");
        command.Subcommands.Add(setCommand);
        command.Subcommands.Add(listCommand);
        return command;
    }

    private static Command BuildDoctorCommand()
    {
        var scanPathOption = new Option<string?>("--scan-path")
        {
            Description = "Where to scan for plaintext secrets left on disk. Default: the manifest's directory.",
        };

        var command = new Command("doctor", "Diagnose the environment: vendor tools, secret resolution, plaintext leaks.");
        command.Options.Add(scanPathOption);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var manifestPath = parseResult.GetValue(GlobalCliOptions.Manifest)!;
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var scanPath = parseResult.GetValue(scanPathOption);

            return CommandRunner.RunWithManifestAsync(
                manifestPath, verbose, noColor,
                (context, ct) => new DoctorCommandHandler().RunAsync(context, scanPath, ct),
                cancellationToken);
        });

        return command;
    }

    private static Command BuildToolsCommand()
    {
        var toolIdArgument = new Argument<string?>("tool-id")
        {
            Description = "Tool to install. Default: every tool with an automatic download for this OS.",
            Arity = ArgumentArity.ZeroOrOne,
            DefaultValueFactory = _ => null,
        };

        var installCommand = new Command("install", "Download vendor tools BuildPort drives but does not ship.");
        installCommand.Arguments.Add(toolIdArgument);
        installCommand.SetAction((parseResult, cancellationToken) =>
        {
            var verbose = parseResult.GetValue(GlobalCliOptions.Verbose);
            var noColor = parseResult.GetValue(GlobalCliOptions.NoColor);
            var toolId = parseResult.GetValue(toolIdArgument);

            return CommandRunner.RunSafelyAsync(verbose, async ct =>
            {
                var (logger, tools, httpClient) = CompositionRootFactory.BuildToolProvider(
                    verbose, ConsoleLogger.ShouldUseColor(noColor));
                using var _ = httpClient;
                return await new ToolsInstallCommandHandler().RunAsync(logger, tools, toolId, ct).ConfigureAwait(false);
            }, cancellationToken);
        });

        var command = new Command("tools", "Manage vendor build/upload tools.");
        command.Subcommands.Add(installCommand);
        return command;
    }
}
