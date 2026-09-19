namespace BuildPort.Core.Tests.Validation;

/// <summary>Builds throwaway Unity-build-shaped folders under the OS temp directory for validation tests.</summary>
public sealed class UnityBuildFixture : IDisposable
{
    public string Root { get; }

    public UnityBuildFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "BuildPortTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>Creates a minimal but valid Unity build: one exe, its _Data folder, and a crash handler.</summary>
    public string CreateValidBuild(string exeName = "Game.exe")
    {
        WriteFile(exeName, "fake exe bytes");
        Directory.CreateDirectory(Path.Combine(Root, Path.GetFileNameWithoutExtension(exeName) + "_Data"));
        WriteFile("UnityCrashHandler64.exe", "fake crash handler");
        return Root;
    }

    public void WriteFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    public void CreateDirectory(string relativePath) => Directory.CreateDirectory(Path.Combine(Root, relativePath));

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
