using System.Text.RegularExpressions;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Interaction;

namespace BuildPort.Core.Targets.Steam;

public sealed partial class SteamCmdInteraction
{
    private readonly string _targetName;
    private readonly string? _password;
    private readonly IUserPrompt _prompt;
    private readonly IReleaseProgress _progress;
    private readonly IBuildPortLogger _logger;
    private readonly CancellationTokenSource _abortSource;

    private bool _passwordSent;
    private bool _guardHandled;
    private bool _uploading;

    public SteamCmdInteraction(
        string targetName,
        string? password,
        IUserPrompt prompt,
        IReleaseProgress progress,
        IBuildPortLogger logger,
        CancellationTokenSource abortSource)
    {
        _targetName = targetName;
        _password = password;
        _prompt = prompt;
        _progress = progress;
        _logger = logger;
        _abortSource = abortSource;
    }

    public string? FailureMessage { get; private set; }

    public bool GuardPromptShown { get; private set; }

    public async Task<string?> HandleLineAsync(string line, CancellationToken cancellationToken)
    {
        // steamcmd prints two 0-100% sequences: scanning local content, then uploading. Only the
        // upload drives the bar; otherwise it fills during the scan and restarts from zero.
        if (line.Contains("Uploading content", StringComparison.OrdinalIgnoreCase))
        {
            _uploading = true;
        }

        if (_uploading && SteamCmdOutputAnalyzer.TryParseProgressPercent(line, out var percent))
        {
            _progress.TargetProgress(_targetName, Math.Clamp(percent / 100.0, 0.0, 1.0));
        }

        if (!_passwordSent && _password is not null && PasswordPromptPattern().IsMatch(line.Trim()))
        {
            _passwordSent = true;
            return _password;
        }

        if (_guardHandled)
        {
            return null;
        }

        var lower = line.ToLowerInvariant();
        if (!SteamGuardTriggerPattern().IsMatch(lower))
        {
            return null;
        }

        _guardHandled = true;
        GuardPromptShown = true;

        if (MobileConfirmationHintPattern().IsMatch(lower))
        {
            _logger.Info(
                $"steamcmd '{_targetName}': Steam Guard is asking for a mobile app confirmation, not a code. " +
                "Approve the login request on your phone; nothing is sent back on stdin for this prompt.");
            return null;
        }

        if (!_prompt.IsInteractive)
        {
            FailureMessage =
                $"Target '{_targetName}': steamcmd is asking for a Steam Guard code, but BuildPort is running " +
                "non-interactively. Run this release once interactively (the GUI, or the CLI from a real " +
                "terminal) so steamcmd can accept the code and cache the session; later non-interactive runs " +
                "will then reuse that cached session.";
            _abortSource.Cancel();
            return null;
        }

        var code = await _prompt.RequestAsync(
            new UserPromptRequest
            {
                TargetName = _targetName,
                Title = "Steam Guard code required",
                Message = "steamcmd is asking for a Steam Guard code to finish logging in to Steam. Check your " +
                          "email or authenticator app and enter the code.",
                IsSecret = true,
            },
            cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrEmpty(code))
        {
            FailureMessage =
                $"Target '{_targetName}': steamcmd asked for a Steam Guard code, but none was provided. Publish aborted.";
            _abortSource.Cancel();
            return null;
        }

        return code;
    }

    [GeneratedRegex("steam guard|guard code|authentication code|auth code", RegexOptions.IgnoreCase)]
    private static partial Regex SteamGuardTriggerPattern();

    [GeneratedRegex("mobile|confirm")]
    private static partial Regex MobileConfirmationHintPattern();

    [GeneratedRegex(@"^password\s*:?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PasswordPromptPattern();
}
