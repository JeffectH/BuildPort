using BuildPort.Core.Interaction;

namespace BuildPort.Cli.Secrets;

public sealed class ConsoleUserPrompt : IUserPrompt
{
    private readonly ISecretInputReader _reader;

    public ConsoleUserPrompt(ISecretInputReader reader) => _reader = reader;

    public bool IsInteractive => !Console.IsInputRedirected;

    public Task<string?> RequestAsync(UserPromptRequest request, CancellationToken cancellationToken)
        => _reader.ReadAsync($"[{request.TargetName}] {request.Title}: {request.Message}{Environment.NewLine}> ", cancellationToken);
}
