using BuildPort.Core.Manifest;

namespace BuildPort.Core.Artifacts;

/// <summary>
/// Adapts <see cref="TemplateRenderer"/> to <see cref="IFileNameTemplate"/>. Sanitizing happens
/// here and only here: a rendered value becomes a file name at this point, whereas the same
/// placeholders elsewhere (a store's build description) must keep characters like ':' intact.
/// </summary>
public sealed class FileNameTemplate : IFileNameTemplate
{
    private readonly TemplateRenderer _renderer;

    public FileNameTemplate(TemplateRenderer renderer) => _renderer = renderer;

    public static FileNameTemplate ForRelease(ReleaseManifest manifest)
        => new(TemplateRenderer.ForTarget(manifest.Version, manifest.Game, target: string.Empty));

    public string Render(string template) => TemplateRenderer.SanitizeFileName(_renderer.Render(template));
}
