using BuildPort.Core.Targets;

namespace BuildPort.Core.Tests.Pipeline.Fakes;

/// <summary>
/// Scripted <see cref="ITarget"/> for pipeline tests. Lives next to the pipeline tests rather than
/// in the shared <c>Fakes/</c> folder because the real target implementations (Steam, SFTP, Exec, ...)
/// are being written there in parallel by someone else.
/// </summary>
public sealed class FakeTarget : ITarget
{
    public string Type { get; }

    public Func<TargetContext, CancellationToken, Task<PreflightResult>> OnPreflight { get; set; }
        = (context, _) => Task.FromResult(PreflightResult.Ok(context.Definition.Name));

    public Func<TargetContext, CancellationToken, Task<TargetResult>> OnPublish { get; set; }
        = (context, _) => Task.FromResult(TargetResult.Success(context.Definition.Name));

    public List<TargetContext> PreflightCalls { get; } = [];

    public List<TargetContext> PublishCalls { get; } = [];

    public FakeTarget(string type) => Type = type;

    public static FakeTarget ThatThrowsOnPreflight(string type, Exception exception)
    {
        var target = new FakeTarget(type);
        target.OnPreflight = (_, _) => throw exception;
        return target;
    }

    public static FakeTarget ThatFailsPreflight(string type, params string[] errors)
    {
        var target = new FakeTarget(type);
        target.OnPreflight = (context, _) => Task.FromResult(PreflightResult.Failed(context.Definition.Name, errors));
        return target;
    }

    public static FakeTarget ThatThrowsOnPublish(string type, Exception exception)
    {
        var target = new FakeTarget(type);
        target.OnPublish = (_, _) => throw exception;
        return target;
    }

    public static FakeTarget ThatFailsPublish(string type, string message)
    {
        var target = new FakeTarget(type);
        target.OnPublish = (context, _) => Task.FromResult(TargetResult.Failure(context.Definition.Name, message));
        return target;
    }

    public static FakeTarget ThatSucceedsPublish(string type, string? publicUrl = null)
    {
        var target = new FakeTarget(type);
        target.OnPublish = (context, _) => Task.FromResult(TargetResult.Success(context.Definition.Name, publicUrl: publicUrl));
        return target;
    }

    public Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        PreflightCalls.Add(context);
        return OnPreflight(context, cancellationToken);
    }

    public Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        PublishCalls.Add(context);
        return OnPublish(context, cancellationToken);
    }
}
