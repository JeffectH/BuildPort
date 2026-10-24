using BuildPort.Core.Artifacts;
using BuildPort.Core.Manifest;
using BuildPort.Core.Tests.Fakes;
using Xunit;

namespace BuildPort.Core.Tests.Artifacts;

public sealed class ArtifactResolverTests : IDisposable
{
    private readonly string _root;

    public ArtifactResolverTests()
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
    public async Task ResolveAsync_Directory_RelativePathResolvedFromBaseDirectoryAndSized()
    {
        var baseDir = CreateDir();
        var buildDir = Path.Combine(baseDir, "build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "a.bin"), new string('x', 10));
        File.WriteAllText(Path.Combine(buildDir, "b.bin"), new string('x', 20));

        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
        });

        var resolver = CreateResolver(manifest, baseDir);
        var resolved = await resolver.ResolveAsync("build", CancellationToken.None);

        Assert.Equal(ArtifactKind.Directory, resolved.Kind);
        Assert.Equal(Path.GetFullPath(buildDir), resolved.Path);
        Assert.Equal(30, resolved.SizeBytes);
    }

    [Fact]
    public async Task ResolveAsync_File_AbsolutePathUsedAsIsAndSized()
    {
        var baseDir = CreateDir();
        var fileDir = CreateDir();
        var filePath = Path.Combine(fileDir, "installer.exe");
        File.WriteAllText(filePath, new string('y', 42));

        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["installer"] = new() { Name = "installer", Kind = ArtifactKind.File, Path = filePath },
        });

        var resolver = CreateResolver(manifest, baseDir);
        var resolved = await resolver.ResolveAsync("installer", CancellationToken.None);

        Assert.Equal(ArtifactKind.File, resolved.Kind);
        Assert.Equal(Path.GetFullPath(filePath), resolved.Path);
        Assert.Equal(42, resolved.SizeBytes);
    }

    [Fact]
    public async Task ResolveAsync_MissingDirectory_ErrorNamesAbsolutePathThatWasChecked()
    {
        var baseDir = CreateDir();
        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "missing" },
        });

        var resolver = CreateResolver(manifest, baseDir);
        var expectedAbsolutePath = Path.GetFullPath(Path.Combine(baseDir, "missing"));

        var ex = await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => resolver.ResolveAsync("build", CancellationToken.None));

        Assert.Contains(expectedAbsolutePath, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveAsync_UnknownArtifactName_ErrorListsAvailableNames()
    {
        var baseDir = CreateDir();
        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            ["installer"] = new() { Name = "installer", Kind = ArtifactKind.File, Path = "installer.exe" },
        });

        var resolver = CreateResolver(manifest, baseDir);

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => resolver.ResolveAsync("nope", CancellationToken.None));

        Assert.Contains("build", ex.Message, StringComparison.Ordinal);
        Assert.Contains("installer", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveAsync_Zip_PackagesFromSourceUsingTemplateAndMatchesRealSize()
    {
        var baseDir = CreateDir();
        var buildDir = Path.Combine(baseDir, "build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "a.bin"), "hello world");

        var workingDir = CreateDir();
        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            ["release-zip"] = new()
            {
                Name = "release-zip",
                Kind = ArtifactKind.Zip,
                From = "build",
                FileNameTemplate = "{game}_{version}.zip",
            },
        });

        var resolver = CreateResolver(manifest, baseDir, workingDir);
        var resolved = await resolver.ResolveAsync("release-zip", CancellationToken.None);

        Assert.Equal(ArtifactKind.Zip, resolved.Kind);
        Assert.Equal(Path.Combine(Path.GetFullPath(workingDir), "TestGame_1.0.0.zip"), resolved.Path);
        Assert.True(File.Exists(resolved.Path));
        Assert.Equal(new FileInfo(resolved.Path).Length, resolved.SizeBytes);
    }

    [Fact]
    public async Task ResolveAsync_ConcurrentRequestsForSameZip_CompressExactlyOnce()
    {
        var baseDir = CreateDir();
        var buildDir = Path.Combine(baseDir, "build");
        Directory.CreateDirectory(buildDir);
        for (var i = 0; i < 50; i++)
        {
            File.WriteAllText(Path.Combine(buildDir, $"file{i}.bin"), new string('z', 20_000));
        }

        var workingDir = CreateDir();
        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            ["release-zip"] = new()
            {
                Name = "release-zip",
                Kind = ArtifactKind.Zip,
                From = "build",
                FileNameTemplate = "{game}_{version}.zip",
            },
        });

        var countingPackager = new CountingZipPackager();
        var resolver = new ArtifactResolver(
            manifest, baseDir, workingDir, countingPackager, new RecordingLogger(), new FakeFileNameTemplate());

        var task1 = resolver.ResolveAsync("release-zip", CancellationToken.None);
        var task2 = resolver.ResolveAsync("release-zip", CancellationToken.None);

        var results = await Task.WhenAll(task1, task2);

        Assert.Equal(1, countingPackager.CreateCallCount);
        Assert.Equal(results[0].Path, results[1].Path);
        Assert.Equal(results[0].SizeBytes, results[1].SizeBytes);
    }

    [Fact]
    public async Task IsMaterialized_Zip_FalseBeforeResolveTrueAfterWithoutForcingResolveItself()
    {
        var baseDir = CreateDir();
        var buildDir = Path.Combine(baseDir, "build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "a.bin"), "hello");

        var workingDir = CreateDir();
        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            ["release-zip"] = new()
            {
                Name = "release-zip",
                Kind = ArtifactKind.Zip,
                From = "build",
                FileNameTemplate = "{game}_{version}.zip",
            },
        });

        var resolver = CreateResolver(manifest, baseDir, workingDir);

        Assert.False(resolver.IsMaterialized("release-zip"));
        Assert.Empty(Directory.GetFiles(workingDir));

        await resolver.ResolveAsync("release-zip", CancellationToken.None);

        Assert.True(resolver.IsMaterialized("release-zip"));
    }

    [Fact]
    public void IsMaterialized_DirectoryAndFile_ReflectExistenceWithoutThrowing()
    {
        var baseDir = CreateDir();
        var buildDir = Path.Combine(baseDir, "build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "a.bin"), "a");

        var manifest = BuildManifest(new Dictionary<string, ArtifactDefinition>
        {
            ["build"] = new() { Name = "build", Kind = ArtifactKind.Directory, Path = "build" },
            ["missing-build"] = new() { Name = "missing-build", Kind = ArtifactKind.Directory, Path = "nope" },
        });

        var resolver = CreateResolver(manifest, baseDir);

        Assert.True(resolver.IsMaterialized("build"));
        Assert.False(resolver.IsMaterialized("missing-build"));
    }

    private string CreateDir()
    {
        var dir = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static ReleaseManifest BuildManifest(IReadOnlyDictionary<string, ArtifactDefinition> artifacts) => new()
    {
        Version = "1.0.0",
        Game = "TestGame",
        Artifacts = artifacts,
        Targets = [],
    };

    private static ArtifactResolver CreateResolver(ReleaseManifest manifest, string baseDir, string? workingDir = null)
        => new(manifest, baseDir, workingDir ?? baseDir, new ZipPackager(), new RecordingLogger(), new FakeFileNameTemplate());

    /// <summary>
    /// Test-only stand-in for the not-yet-written BuildPort.Core.Manifest.TemplateRenderer.
    /// Supports exactly the substitutions ArtifactResolver's tests need.
    /// </summary>
    private sealed class FakeFileNameTemplate : IFileNameTemplate
    {
        public string Render(string template)
            => template.Replace("{game}", "TestGame").Replace("{version}", "1.0.0");
    }

    /// <summary>Counts real ZipPackager.CreateAsync calls to prove single-flight caching works.</summary>
    private sealed class CountingZipPackager : ZipPackager
    {
        private int _createCallCount;

        public int CreateCallCount => _createCallCount;

        public override async Task CreateAsync(
            string sourceDirectory,
            string destinationZipPath,
            System.IO.Compression.CompressionLevel compressionLevel = System.IO.Compression.CompressionLevel.Optimal,
            ZipProgress? onProgress = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _createCallCount);
            await base.CreateAsync(sourceDirectory, destinationZipPath, compressionLevel, onProgress, cancellationToken);
        }
    }
}
