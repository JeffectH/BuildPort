namespace BuildPort.Core.Interaction;

public sealed record UserPromptRequest
{
    public required string TargetName { get; init; }

    public required string Title { get; init; }

    public required string Message { get; init; }

    public bool IsSecret { get; init; } = true;
}

public interface IUserPrompt
{
    bool IsInteractive { get; }

    Task<string?> RequestAsync(UserPromptRequest request, CancellationToken cancellationToken);
}

public sealed class NonInteractivePrompt : IUserPrompt
{
    public static NonInteractivePrompt Instance { get; } = new();

    private NonInteractivePrompt()
    {
    }

    public bool IsInteractive => false;

    public Task<string?> RequestAsync(UserPromptRequest request, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);
}
