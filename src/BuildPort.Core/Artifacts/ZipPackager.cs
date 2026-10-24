using System.IO.Compression;

namespace BuildPort.Core.Artifacts;

/// <summary>
/// Reports progress while <see cref="ZipPackager"/> packs a folder.
/// </summary>
/// <param name="processedFiles">Files written to the archive so far, including <paramref name="currentFile"/>.</param>
/// <param name="totalFiles">Total files that will be written.</param>
/// <param name="currentFile">Archive-relative path (forward slashes) of the file just written.</param>
public delegate void ZipProgress(int processedFiles, int totalFiles, string currentFile);

/// <summary>
/// Packs a directory into a single zip using <see cref="System.IO.Compression"/> only.
/// A build routinely weighs gigabytes and up to three targets (Yandex.Disk, Google Drive, a
/// plain server upload) all want the same zip, so <see cref="ArtifactResolver"/> calls this
/// exactly once per release and hands the same file to all of them - this type has no opinion
/// on reuse itself, it just makes a single call safe to trust.
/// </summary>
public class ZipPackager
{
    /// <summary>
    /// Packs every file under <paramref name="sourceDirectory"/> into a zip at
    /// <paramref name="destinationZipPath"/>.
    /// </summary>
    /// <remarks>
    /// The archive is written to a temporary file next to the destination and only moved into
    /// place once it is fully written and closed. A consumer (a target, or a re-run of this same
    /// method) must never be able to observe a half-written zip at <paramref name="destinationZipPath"/> -
    /// the same rule BuildPort applies to uploads.
    /// </remarks>
    public virtual async Task CreateAsync(
        string sourceDirectory,
        string destinationZipPath,
        CompressionLevel compressionLevel = CompressionLevel.Optimal,
        ZipProgress? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var sourceFull = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(sourceFull))
        {
            throw new DirectoryNotFoundException(
                $"Cannot zip '{sourceFull}': the directory does not exist. Check the artifact's " +
                "'path' entry in the manifest, or that the build actually produced this folder.");
        }

        var destinationFull = Path.GetFullPath(destinationZipPath);

        // Snapshot the file list once, up front, before anything is written. This is both what
        // makes the entry order reproducible and what lets us exclude the destination zip itself
        // when it already sits inside the folder being packed (a re-run over a previous zip) -
        // otherwise the archive would end up containing itself.
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var entries = Directory.EnumerateFiles(sourceFull, "*", SearchOption.AllDirectories)
            .Where(file => !string.Equals(Path.GetFullPath(file), destinationFull, pathComparison))
            .Select(file => new ZipEntrySource(file, ToArchivePath(Path.GetRelativePath(sourceFull, file))))
            .OrderBy(entry => entry.ArchivePath, StringComparer.Ordinal)
            .ToList();

        if (entries.Count == 0)
        {
            throw new InvalidOperationException(
                $"'{sourceFull}' contains no files to zip. An empty archive almost always means a " +
                "wrong path in the manifest rather than an intentional empty release - check the " +
                "artifact's 'path' (and, if a zip already sits here from a previous run, that it " +
                "wasn't the only file in the folder).");
        }

        var destinationDirectory = Path.GetDirectoryName(destinationFull);
        if (!string.IsNullOrEmpty(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var tempDirectory = string.IsNullOrEmpty(destinationDirectory) ? "." : destinationDirectory;
        var tempPath = Path.Combine(tempDirectory, $"{Path.GetFileName(destinationFull)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var fileStream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);

                for (var i = 0; i < entries.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var entry = entries[i];
                    var zipEntry = archive.CreateEntry(entry.ArchivePath, compressionLevel);

                    await using var entryStream = zipEntry.Open();
                    await using var sourceStream = new FileStream(entry.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    await sourceStream.CopyToAsync(entryStream, cancellationToken).ConfigureAwait(false);

                    onProgress?.Invoke(i + 1, entries.Count, entry.ArchivePath);
                }
            }

            // Only now, with the archive fully written and the file handle closed, is it safe to
            // hand it a real name. overwrite:true because re-running a release over a stale zip
            // from a previous attempt is the expected case, not an error.
            File.Move(tempPath, destinationFull, overwrite: true);
        }
        catch
        {
            // Best-effort: the temp file may not exist yet if we failed before it was created.
            // File.Delete is a no-op for a missing path, so no existence check is needed here.
            File.Delete(tempPath);
            throw;
        }
    }

    private static string ToArchivePath(string relativePath)
        => relativePath.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');

    private sealed record ZipEntrySource(string SourcePath, string ArchivePath);
}
