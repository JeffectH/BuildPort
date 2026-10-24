using BuildPort.Core.Interaction;

namespace BuildPort.Gui.Services;

/// <summary>
/// Shows engine prompts (Steam Guard) as dialogs. Several platforms can upload at once, so prompts
/// are queued: two dialogs never stack on top of each other.
/// </summary>
public sealed class GuiUserPrompt : IUserPrompt
{
    private readonly Func<UserPromptRequest, CancellationToken, Task<string?>> _showDialog;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public GuiUserPrompt(Func<UserPromptRequest, CancellationToken, Task<string?>> showDialog)
        => _showDialog = showDialog;

    public bool IsInteractive => true;

    public async Task<string?> RequestAsync(UserPromptRequest request, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await _showDialog(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
