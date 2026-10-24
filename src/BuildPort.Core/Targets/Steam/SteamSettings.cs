using System.Text.RegularExpressions;
using BuildPort.Core.Secrets;

namespace BuildPort.Core.Targets.Steam;

public sealed partial record SteamSettings
{
    public required string AppId { get; init; }

    public required string DepotId { get; init; }

    public string? Branch { get; init; }

    public required string DescriptionTemplate { get; init; }

    public required string UsernameRaw { get; init; }

    public SecretRef? PasswordRef { get; init; }

    public string? SteamCmdPathOverride { get; init; }

    public IReadOnlyList<string> FileExclusions { get; init; } = [];

    public static SteamSettings Parse(TargetContext context)
    {
        var definition = context.Definition;
        var settings = new TargetSettings(definition);

        var appId = settings.GetRequiredString("app_id");
        RequireDigits(appId, "app_id", definition.Name);

        var depotId = settings.GetRequiredString("depot_id");
        RequireDigits(depotId, "depot_id", definition.Name);

        var credentials = settings.GetSection("credentials");
        var usernameRaw = credentials.GetRequiredString("username");
        var passwordRef = credentials.GetSecretRefOrDefault("password");

        return new SteamSettings
        {
            AppId = appId,
            DepotId = depotId,
            Branch = settings.GetStringOrDefault("branch"),
            DescriptionTemplate = settings.GetStringOrDefault("description") ?? context.Manifest.Description,
            UsernameRaw = usernameRaw,
            PasswordRef = passwordRef,
            SteamCmdPathOverride = settings.GetStringOrDefault("steamcmd_path"),
            FileExclusions = settings.GetStringList("file_exclusions"),
        };
    }

    private static void RequireDigits(string value, string settingName, string targetName)
    {
        if (!DigitsOnlyPattern().IsMatch(value))
        {
            throw new InvalidOperationException(
                $"Target '{targetName}', setting '{settingName}': expected a numeric Steam ID, got '{value}'.");
        }
    }

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex DigitsOnlyPattern();
}
