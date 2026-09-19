using BuildPort.Cli.Cli;
using Xunit;

namespace BuildPort.Core.Tests.Cli;

/// <summary>
/// Argument parsing for `publish`, exercised through the real command tree
/// (<see cref="CliApp.BuildRootCommand"/>) but without invoking anything - only
/// <see cref="PublishCliOptions.ToPublishOptions"/> reading back the parsed values.
/// </summary>
public sealed class PublishCliOptionsTests
{
    [Fact]
    public void Parse_TargetRepeatedTwice_CollectsBothValuesInOrder()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(["publish", "--target", "steam", "--target", "yandex-disk"]);

        Assert.Empty(parseResult.Errors);
        var options = PublishCliOptions.ToPublishOptions(parseResult);

        Assert.NotNull(options.Targets);
        Assert.Equal(["steam", "yandex-disk"], options.Targets);
    }

    [Fact]
    public void Parse_NoTargetOption_TargetsIsNull_MeaningEveryTargetInTheManifest()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(["publish"]);

        var options = PublishCliOptions.ToPublishOptions(parseResult);

        Assert.Null(options.Targets);
    }

    [Fact]
    public void Parse_DryRunFlag_IsTrueOnlyWhenPassed()
    {
        var withFlag = PublishCliOptions.ToPublishOptions(CliApp.BuildRootCommand().Parse(["publish", "--dry-run"]));
        var withoutFlag = PublishCliOptions.ToPublishOptions(CliApp.BuildRootCommand().Parse(["publish"]));

        Assert.True(withFlag.DryRun);
        Assert.False(withoutFlag.DryRun);
    }

    [Fact]
    public void Parse_RetryFailedFlag_IsTrueOnlyWhenPassed()
    {
        var withFlag = PublishCliOptions.ToPublishOptions(CliApp.BuildRootCommand().Parse(["publish", "--retry-failed"]));
        var withoutFlag = PublishCliOptions.ToPublishOptions(CliApp.BuildRootCommand().Parse(["publish"]));

        Assert.True(withFlag.RetryFailed);
        Assert.False(withoutFlag.RetryFailed);
    }

    [Fact]
    public void Parse_NoReportOption_ReportPathIsNull_MeaningTheDefaultNextToTheManifest()
    {
        var options = PublishCliOptions.ToPublishOptions(CliApp.BuildRootCommand().Parse(["publish"]));
        Assert.Null(options.ReportPath);
    }

    [Fact]
    public void Parse_ReportOption_IsReadBack()
    {
        var options = PublishCliOptions.ToPublishOptions(
            CliApp.BuildRootCommand().Parse(["publish", "--report", "out/report.json"]));

        Assert.Equal("out/report.json", options.ReportPath);
    }

    [Fact]
    public void Parse_ManifestOption_DefaultsToReleaseYamlInTheCurrentDirectory()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(["publish"]);
        Assert.Equal("release.yaml", parseResult.GetValue(GlobalCliOptions.Manifest));
    }

    [Fact]
    public void Parse_ManifestOption_IsRecursive_ReadableAfterTheSubcommandName()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(["publish", "--manifest", "custom.yaml"]);
        Assert.Equal("custom.yaml", parseResult.GetValue(GlobalCliOptions.Manifest));
    }

    [Fact]
    public void Parse_VerboseAndNoColor_DefaultToFalse()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(["publish"]);
        Assert.False(parseResult.GetValue(GlobalCliOptions.Verbose));
        Assert.False(parseResult.GetValue(GlobalCliOptions.NoColor));
    }

    [Fact]
    public void Parse_AllPublishOptionsTogether_EachIsIndependent()
    {
        var parseResult = CliApp.BuildRootCommand().Parse(
            ["--verbose", "publish", "--dry-run", "--target", "a", "--report", "r.json"]);

        Assert.Empty(parseResult.Errors);
        var options = PublishCliOptions.ToPublishOptions(parseResult);

        Assert.True(options.DryRun);
        Assert.False(options.RetryFailed);
        Assert.Equal(["a"], options.Targets);
        Assert.Equal("r.json", options.ReportPath);
        Assert.True(parseResult.GetValue(GlobalCliOptions.Verbose));
    }
}
