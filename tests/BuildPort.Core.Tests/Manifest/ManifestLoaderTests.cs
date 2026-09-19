using BuildPort.Core.Manifest;
using Xunit;

namespace BuildPort.Core.Tests.Manifest;

public sealed class ManifestLoaderTests
{
    [Fact]
    public void LoadFromFile_ExampleManifest_LoadsWithoutErrors()
    {
        var manifest = ManifestLoader.LoadFromFile(FindExampleManifestPath());

        Assert.Equal("0.9.10", manifest.Version);
        Assert.Equal("Skyline Rally: Redux", manifest.Game);

        // Named rather than counted: the example doubles as documentation and gains entries over time.
        Assert.Equal(
            ["vk_build", "windows_build", "windows_zip"],
            manifest.Artifacts.Keys.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            ["steam-playtest", "vk", "yandex-disk", "sftp"],
            manifest.Targets.Select(target => target.Name));
    }

    [Fact]
    public void LoadFromFile_ExampleManifest_ParsesArtifacts()
    {
        var manifest = ManifestLoader.LoadFromFile(FindExampleManifestPath());

        var windowsBuild = manifest.Artifacts["windows_build"];
        Assert.Equal(ArtifactKind.Directory, windowsBuild.Kind);
        Assert.Equal("build/windows", windowsBuild.Path);
        Assert.Null(windowsBuild.From);

        var zip = manifest.Artifacts["windows_zip"];
        Assert.Equal(ArtifactKind.Zip, zip.Kind);
        Assert.Equal("windows_build", zip.From);
        Assert.Null(zip.Path);
        Assert.Equal("{game}_{version}.zip", zip.FileNameTemplate);
    }

    [Fact]
    public void LoadFromFile_ExampleManifest_ParsesValidationRules()
    {
        var manifest = ManifestLoader.LoadFromFile(FindExampleManifestPath());

        Assert.True(manifest.Validation.UnityDefaults);
        Assert.Equal(2, manifest.Validation.Rules.Count);

        var hashRule = manifest.Validation.Rules.Single(r => r.FileHash is not null);
        Assert.Equal("windows_build", hashRule.Artifact);
        Assert.Equal("steam_api64.dll", hashRule.FileHash!.Path);
        Assert.All(hashRule.FileHash.Sha256, hash => Assert.Equal(64, hash.Length));
        Assert.All(hashRule.FileHash.Sha256, hash => Assert.Equal(hash.ToUpperInvariant(), hash));
    }

    [Fact]
    public void LoadFromFile_ExampleManifest_ParsesTargetsAndDefaultsNameFromType()
    {
        var manifest = ManifestLoader.LoadFromFile(FindExampleManifestPath());

        var steam = manifest.Targets.Single(t => t.Type == "steam");
        Assert.Equal("steam-playtest", steam.Name); // explicit name overrides the type default

        var yandex = manifest.Targets.Single(t => t.Type == "yandex-disk");
        Assert.Equal("yandex-disk", yandex.Name); // no explicit name -> defaults to type

        Assert.DoesNotContain("type", yandex.Settings.Keys);
        Assert.DoesNotContain("name", yandex.Settings.Keys);
        Assert.DoesNotContain("artifact", yandex.Settings.Keys);
        Assert.Contains("token", yandex.Settings.Keys);
        Assert.Contains("remote_path", yandex.Settings.Keys);
    }

    [Fact]
    public void LoadFromText_MissingVersion_Throws()
    {
        const string yaml = """
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("version"));
    }

    [Fact]
    public void LoadFromText_MissingGame_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("game"));
    }

    [Fact]
    public void LoadFromText_EmptyArtifacts_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts: {}
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("artifacts"));
    }

    [Fact]
    public void LoadFromText_DirectoryArtifactWithoutPath_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("build") && e.Contains("path"));
    }

    [Fact]
    public void LoadFromText_ZipArtifactWithPath_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
              packaged:
                type: zip
                from: build
                path: "should-not-be-here"
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("packaged") && e.Contains("path"));
    }

    [Fact]
    public void LoadFromText_ZipArtifactWithoutFrom_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              packaged:
                type: zip
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("packaged") && e.Contains("from"));
    }

    [Fact]
    public void LoadFromText_ZipFromMissingArtifact_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              packaged:
                type: zip
                from: does_not_exist
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("does_not_exist"));
    }

    [Fact]
    public void LoadFromText_ZipFromSelf_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              packaged:
                type: zip
                from: packaged
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("references itself"));
    }

    [Fact]
    public void LoadFromText_ZipFromZip_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
              first_zip:
                type: zip
                from: build
              second_zip:
                type: zip
                from: first_zip
            targets:
              - type: steam
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("second_zip") && e.Contains("zip"));
    }

    [Fact]
    public void LoadFromText_TargetWithoutType_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("type"));
    }

    [Fact]
    public void LoadFromText_DuplicateTargetNamesDefaultedFromType_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("steam") && e.Contains("name"));
    }

    [Fact]
    public void LoadFromText_TargetArtifactReferenceMissing_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: does_not_exist
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("does_not_exist"));
    }

    [Fact]
    public void LoadFromText_ValidationRuleArtifactReferenceMissing_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            validation:
              rules:
                - artifact: does_not_exist
                  forbidden: ["*.pdb"]
            targets:
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("does_not_exist"));
    }

    [Fact]
    public void LoadFromText_FileHashWithWrongLength_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            validation:
              rules:
                - artifact: build
                  file_hash:
                    path: "steam_api64.dll"
                    sha256: ["AB"]
            targets:
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("sha256"));
    }

    [Fact]
    public void LoadFromText_FileHashSha256_NormalizesToUppercase()
    {
        var lowerHash = new string('a', 64);
        var yaml = $"""
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            validation:
              rules:
                - artifact: build
                  file_hash:
                    path: "steam_api64.dll"
                    sha256: ["{lowerHash}"]
            targets:
              - type: steam
                artifact: build
            """;

        var manifest = ManifestLoader.LoadFromText(yaml, "test.yaml");

        Assert.Equal(lowerHash.ToUpperInvariant(), manifest.Validation.Rules[0].FileHash!.Sha256[0]);
    }

    [Fact]
    public void LoadFromText_UnknownTopLevelKey_Throws()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targts:
              - type: steam
                artifact: build
            targets:
              - type: steam
                artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("targts"));
    }

    [Fact]
    public void LoadFromText_MultipleErrors_AllCollectedInSingleException()
    {
        const string yaml = """
            game: "Game"
            artifacts: {}
            targets:
              - artifact: build
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.True(ex.Errors.Count >= 3);
        Assert.Contains(ex.Errors, e => e.Contains("version"));
        Assert.Contains(ex.Errors, e => e.Contains("artifacts"));
        Assert.Contains(ex.Errors, e => e.Contains("type"));
    }

    [Fact]
    public void LoadFromText_RawSecretInTargetSettings_Throws()
    {
        var fakeToken = "ghp_" + new string('a', 36);
        var yaml = $"""
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
                token: "{fakeToken}"
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("secret") && e.Contains("keystore:"));
    }

    [Fact]
    public void LoadFromText_RawHexSecretNestedInTargetSettings_Throws()
    {
        var hexToken = new string('f', 40);
        var yaml = $"""
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
                credentials:
                  password: "{hexToken}"
            """;

        var ex = Assert.Throws<ManifestValidationException>(() => ManifestLoader.LoadFromText(yaml, "test.yaml"));

        Assert.Contains(ex.Errors, e => e.Contains("credentials.password"));
    }

    [Fact]
    public void LoadFromText_SecretRefValuesAreNotFlagged()
    {
        const string yaml = """
            version: "1.0.0"
            game: "Game"
            artifacts:
              build:
                type: directory
                path: "build"
            targets:
              - type: steam
                artifact: build
                token: "env:BUILDPORT_STEAM_TOKEN"
                password: "keystore:buildport/steam/password"
            """;

        var manifest = ManifestLoader.LoadFromText(yaml, "test.yaml");

        Assert.Equal("env:BUILDPORT_STEAM_TOKEN", manifest.Targets[0].Settings["token"]);
    }

    [Fact]
    public void LoadFromFile_MissingFile_Throws()
        => Assert.Throws<FileNotFoundException>(() => ManifestLoader.LoadFromFile(@"Z:\does\not\exist.yaml"));

    /// <summary>
    /// Walks up from the test output directory looking for "examples/release.yaml" itself, rather
    /// than a solution file name - the solution file has already changed format once (.slnx to
    /// .sln), and the example manifest's own presence is the only thing this test actually needs.
    /// </summary>
    private static string FindExampleManifestPath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "examples", "release.yaml");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException(
            $"Could not find 'examples/release.yaml' by walking up from the test output directory " +
            $"'{AppContext.BaseDirectory}'. Run the tests from within a checkout of the BuildPort repository.");
    }
}
