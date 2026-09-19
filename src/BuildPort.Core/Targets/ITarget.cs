namespace BuildPort.Core.Targets;

/// <summary>One publishing destination: a store, a cloud disk, a server, an arbitrary command.</summary>
public interface ITarget
{
    /// <summary>Value matched against <c>type:</c> in the manifest. Lowercase, kebab-case.</summary>
    string Type { get; }

    /// <summary>
    /// Checks configuration, credentials and the artifact without uploading anything.
    /// Must not mutate remote state, and must not throw for expected problems - report errors instead.
    /// </summary>
    Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken);

    Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken);
}
