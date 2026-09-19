using System.Text;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Targets;

namespace BuildPort.Core.Pipeline;

/// <summary>One target the plan will run, in the order it will run in.</summary>
public sealed record PublishPlanItem
{
    public required TargetDefinition Definition { get; init; }

    public required ITarget Target { get; init; }
}

/// <summary>
/// Size/materialization preview of one target's artifact, for printing a plan under
/// <c>--dry-run</c> without doing the artifact's own work.
/// </summary>
public sealed record PublishPlanArtifactPreview
{
    public required string Name { get; init; }

    public required ArtifactKind Kind { get; init; }

    /// <summary>True when the artifact's underlying path already exists on disk.</summary>
    public required bool Materialized { get; init; }

    /// <summary>
    /// Null when the size cannot be known without doing work the plan must never do for a preview:
    /// packaging a Zip artifact that has not been produced yet. See
    /// <see cref="PublishPlan.DescribeAsync"/> for why a materialized Zip is also null here.
    /// </summary>
    public long? SizeBytes { get; init; }
}

/// <summary>One line of a plan preview: the target and, if it has one, its artifact.</summary>
public sealed record PublishPlanPreview
{
    public required PublishPlanItem Item { get; init; }

    public PublishPlanArtifactPreview? Artifact { get; init; }

    public string ToDisplayLine()
    {
        var target = $"{Item.Definition.Name} ({Item.Definition.Type})";

        if (Artifact is null)
        {
            return $"{target}: no artifact.";
        }

        var sizeText = Artifact.SizeBytes is { } bytes
            ? FormatBytes(bytes)
            : Artifact.Materialized
                ? "already packaged, size unknown without repackaging"
                : "not yet packaged";

        return $"{target}: artifact '{Artifact.Name}' [{Artifact.Kind}], {sizeText}.";
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return $"{value:0.##} {units[unitIndex]}";
    }
}

/// <summary>
/// Every problem found while building a <see cref="PublishPlan"/>, gathered into one throw -
/// the same "show every mistake at once" idiom <c>ManifestValidationException</c> uses, so a typo
/// in <c>--target</c> and an unregistered target type in the same manifest are both reported
/// together instead of one rerun per fix.
/// </summary>
public sealed class PublishPlanException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public PublishPlanException(IReadOnlyList<string> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    private static string BuildMessage(IReadOnlyList<string> errors)
    {
        if (errors.Count == 0)
        {
            throw new ArgumentException("PublishPlanException requires at least one error.", nameof(errors));
        }

        return $"Could not build the publish plan, {errors.Count} problem(s):\n" +
               string.Join('\n', errors.Select(e => $"  - {e}"));
    }
}

/// <summary>
/// The ordered, resolved set of targets one release run will touch: manifest target definitions
/// matched to their <see cref="ITarget"/> implementation, in manifest order (order is
/// significant - a user may rely on the cloud upload landing before the server one that reuses
/// its link), optionally narrowed to a <c>--target</c> selection.
/// </summary>
public sealed class PublishPlan
{
    private readonly ReleaseManifest _manifest;

    public IReadOnlyList<PublishPlanItem> Items { get; }

    private PublishPlan(ReleaseManifest manifest, IReadOnlyList<PublishPlanItem> items)
    {
        _manifest = manifest;
        Items = items;
    }

    /// <param name="manifest">The loaded release manifest.</param>
    /// <param name="availableTargets">
    /// Every <see cref="ITarget"/> implementation the host process knows about. Matched against
    /// each <see cref="TargetDefinition.Type"/>; a type with no match is a hard error.
    /// </param>
    /// <param name="selectedTargetNames">
    /// When non-null (a <c>--target</c> filter), only manifest targets whose
    /// <see cref="TargetDefinition.Name"/> appears here are included. A requested name absent from
    /// the manifest is a hard error. Null means "every target in the manifest".
    /// </param>
    public static PublishPlan Build(
        ReleaseManifest manifest,
        IReadOnlyCollection<ITarget> availableTargets,
        IReadOnlyCollection<string>? selectedTargetNames = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(availableTargets);

        var errors = new List<string>();

        var targetsByType = new Dictionary<string, ITarget>(StringComparer.Ordinal);
        foreach (var target in availableTargets)
        {
            // Two implementations registering the same Type is a composition-root bug, not a
            // manifest problem the user can fix - last one wins rather than throwing here, so it
            // surfaces as a confusing wrong-target-runs bug instead of blocking every release; that
            // trade-off is worth flagging to whoever wires the composition root.
            targetsByType[target.Type] = target;
        }

        IReadOnlyList<TargetDefinition> selectedDefinitions;
        if (selectedTargetNames is null)
        {
            selectedDefinitions = manifest.Targets;
        }
        else
        {
            var manifestNames = manifest.Targets.Select(t => t.Name).ToList();
            var manifestNameSet = new HashSet<string>(manifestNames, StringComparer.Ordinal);
            var availableNamesText = manifestNames.Count == 0
                ? "none"
                : string.Join(", ", manifestNames.OrderBy(n => n, StringComparer.Ordinal));

            foreach (var requested in selectedTargetNames)
            {
                if (!manifestNameSet.Contains(requested))
                {
                    errors.Add(
                        $"--target '{requested}' does not match any target in the manifest. " +
                        $"Targets defined in the manifest: {availableNamesText}.");
                }
            }

            var nameSet = new HashSet<string>(selectedTargetNames, StringComparer.Ordinal);
            selectedDefinitions = [.. manifest.Targets.Where(t => nameSet.Contains(t.Name))];
        }

        var availableTypesText = targetsByType.Count == 0
            ? "none registered"
            : string.Join(", ", targetsByType.Keys.OrderBy(t => t, StringComparer.Ordinal));

        var items = new List<PublishPlanItem>();
        foreach (var definition in selectedDefinitions)
        {
            if (!targetsByType.TryGetValue(definition.Type, out var target))
            {
                errors.Add(
                    $"Target '{definition.Name}' has type '{definition.Type}', which no registered " +
                    $"ITarget implementation handles. Available types: {availableTypesText}.");
                continue;
            }

            items.Add(new PublishPlanItem { Definition = definition, Target = target });
        }

        if (errors.Count > 0)
        {
            throw new PublishPlanException(errors);
        }

        return new PublishPlan(manifest, items);
    }

    /// <summary>
    /// Builds a preview of this plan suitable for printing under <c>--dry-run</c>: for each item,
    /// its artifact's kind, whether it already sits on disk, and a size where getting one is cheap.
    /// </summary>
    /// <remarks>
    /// Directory/File artifacts are always resolved - <see cref="ArtifactResolver.ResolveAsync"/>
    /// only stats an existing path for those kinds, never creates anything. A Zip artifact is
    /// different: <see cref="ArtifactResolver"/> has no "it already exists, just report it" path -
    /// resolving one always repackages, even if the destination file is already sitting there from
    /// an earlier run. Re-zipping a multi-gigabyte build purely to print a dry-run size would be
    /// exactly the "forced packaging" the pipeline promises never to do, so an already-materialized
    /// Zip is reported with <see cref="PublishPlanArtifactPreview.Materialized"/> = true but no
    /// size. Giving <see cref="ArtifactResolver"/> a cheap size accessor for that case is a
    /// follow-up outside this seam's scope - see the implementation report.
    /// </remarks>
    public async Task<IReadOnlyList<PublishPlanPreview>> DescribeAsync(
        ArtifactResolver artifactResolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artifactResolver);

        var previews = new List<PublishPlanPreview>(Items.Count);

        foreach (var item in Items)
        {
            PublishPlanArtifactPreview? preview = null;

            if (item.Definition.Artifact is { } artifactName)
            {
                var definition = _manifest.Artifacts[artifactName];
                var materialized = artifactResolver.IsMaterialized(artifactName);

                long? sizeBytes = null;
                if (definition.Kind != ArtifactKind.Zip)
                {
                    var resolved = await artifactResolver.ResolveAsync(artifactName, cancellationToken)
                        .ConfigureAwait(false);
                    sizeBytes = resolved.SizeBytes;
                }

                preview = new PublishPlanArtifactPreview
                {
                    Name = artifactName,
                    Kind = definition.Kind,
                    Materialized = materialized,
                    SizeBytes = sizeBytes,
                };
            }

            previews.Add(new PublishPlanPreview { Item = item, Artifact = preview });
        }

        return previews;
    }

    /// <summary>Convenience for a quick terminal dump of <see cref="DescribeAsync"/>'s result.</summary>
    public static string ToDisplayText(IReadOnlyList<PublishPlanPreview> previews)
    {
        var builder = new StringBuilder();
        foreach (var preview in previews)
        {
            builder.AppendLine(preview.ToDisplayLine());
        }

        return builder.ToString();
    }
}
