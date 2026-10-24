using System.IO.Compression;
using BuildPort.Core.Artifacts;
using Xunit;

namespace BuildPort.Core.Tests.Artifacts;

public sealed class ZipPackagerTests : IDisposable
{
    private readonly string _root;

    public ZipPackagerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "BuildPortTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAsync_PacksNestedFilesWithExpectedContent()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        File.WriteAllText(Path.Combine(source, "a.txt"), "a");
        File.WriteAllText(Path.Combine(source, "sub", "b.txt"), "b");

        var destination = Path.Combine(_root, "out.zip");
        var packager = new ZipPackager();

        await packager.CreateAsync(source, destination, cancellationToken: CancellationToken.None);

        Assert.True(File.Exists(destination));

        using var archive = ZipFile.OpenRead(destination);
        var names = archive.Entries.Select(e => e.FullName).ToArray();
        Assert.Equal(["a.txt", "sub/b.txt"], names);

        using var readerA = new StreamReader(archive.GetEntry("a.txt")!.Open());
        Assert.Equal("a", await readerA.ReadToEndAsync());

        using var readerB = new StreamReader(archive.GetEntry("sub/b.txt")!.Open());
        Assert.Equal("b", await readerB.ReadToEndAsync());
    }

    [Fact]
    public async Task CreateAsync_UsesForwardSlashesInsideArchive()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(Path.Combine(source, "nested", "deeper"));
        File.WriteAllText(Path.Combine(source, "nested", "deeper", "leaf.txt"), "leaf");

        var destination = Path.Combine(_root, "out.zip");
        var packager = new ZipPackager();

        await packager.CreateAsync(source, destination, cancellationToken: CancellationToken.None);

        using var archive = ZipFile.OpenRead(destination);
        Assert.All(archive.Entries, entry => Assert.DoesNotContain('\\', entry.FullName));
        Assert.Contains(archive.Entries, entry => entry.FullName == "nested/deeper/leaf.txt");
    }

    [Fact]
    public async Task CreateAsync_ProducesSameEntryOrderAcrossRuns()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(Path.Combine(source, "z"));
        Directory.CreateDirectory(Path.Combine(source, "m"));
        File.WriteAllText(Path.Combine(source, "z", "1.bin"), "1");
        File.WriteAllText(Path.Combine(source, "m", "2.bin"), "2");
        File.WriteAllText(Path.Combine(source, "top.bin"), "3");

        var packager = new ZipPackager();
        var dest1 = Path.Combine(_root, "run1.zip");
        var dest2 = Path.Combine(_root, "run2.zip");

        await packager.CreateAsync(source, dest1, cancellationToken: CancellationToken.None);
        await packager.CreateAsync(source, dest2, cancellationToken: CancellationToken.None);

        var names1 = ReadEntryNames(dest1);
        var names2 = ReadEntryNames(dest2);

        Assert.Equal(names1, names2);
        Assert.True(names1.Count > 1);
        Assert.Equal(names1.OrderBy(n => n, StringComparer.Ordinal), names1);
    }

    [Fact]
    public async Task CreateAsync_ExcludesDestinationZipWhenItAlreadySitsInsideSourceFolder()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "keep.txt"), "keep");

        var destination = Path.Combine(source, "output.zip"); // lands inside the folder being packed
        File.WriteAllText(destination, "stale zip from a previous run");

        var packager = new ZipPackager();
        await packager.CreateAsync(source, destination, cancellationToken: CancellationToken.None);

        using var archive = ZipFile.OpenRead(destination);
        var names = archive.Entries.Select(e => e.FullName).ToArray();
        Assert.Equal(["keep.txt"], names);
    }

    [Fact]
    public async Task CreateAsync_CancellationLeavesNoFileAtDestinationOrTempLeftovers()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        for (var i = 0; i < 20; i++)
        {
            File.WriteAllText(Path.Combine(source, $"file{i}.bin"), new string('x', 1024));
        }

        var destination = Path.Combine(_root, "cancelled.zip");
        var packager = new ZipPackager();

        using var cts = new CancellationTokenSource();
        var progressCalls = 0;

        var act = () => packager.CreateAsync(
            source,
            destination,
            onProgress: (processed, _, _) =>
            {
                progressCalls++;
                if (processed == 1)
                {
                    cts.Cancel();
                }
            },
            cancellationToken: cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);

        Assert.True(progressCalls >= 1);
        Assert.False(File.Exists(destination));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task CreateAsync_EmptySourceFolderThrows()
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);

        var packager = new ZipPackager();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => packager.CreateAsync(source, Path.Combine(_root, "empty.zip"), cancellationToken: CancellationToken.None));

        Assert.Contains(source, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateAsync_MissingSourceDirectoryThrowsWithAbsolutePath()
    {
        var source = Path.Combine(_root, "does-not-exist");
        var packager = new ZipPackager();

        var ex = await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => packager.CreateAsync(source, Path.Combine(_root, "out.zip"), cancellationToken: CancellationToken.None));

        Assert.Contains(Path.GetFullPath(source), ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> ReadEntryNames(string zipPath)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        return archive.Entries.Select(e => e.FullName).ToList();
    }
}
