using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

public sealed class ValidationReportTests
{
    [Fact]
    public void Format_SucceedingReport_SaysOk()
    {
        var report = new ValidationReport { Details = ["Files: 3"] };

        var text = report.Format();

        Assert.StartsWith("Validation: OK", text);
        Assert.Contains("Files: 3", text);
    }

    [Fact]
    public void Format_FailingReport_MarksErrorsAndWarningsDistinctlyFromDetails()
    {
        var report = new ValidationReport
        {
            Errors = ["something is broken"],
            Warnings = ["something looks off"],
            Details = ["plain fact"],
        };

        var text = report.Format();

        Assert.StartsWith("Validation: FAILED", text);
        Assert.Contains("ERROR: something is broken", text);
        Assert.Contains("WARNING: something looks off", text);
        Assert.Contains("plain fact", text);
        Assert.DoesNotContain("ERROR: plain fact", text);
    }

    [Fact]
    public void Succeeded_IsFalseWheneverThereIsAtLeastOneError()
    {
        var report = new ValidationReport { Errors = ["boom"] };

        Assert.False(report.Succeeded);
    }

    [Fact]
    public void Merge_CombinesErrorsWarningsAndDetailsFromAllReports()
    {
        var first = new ValidationReport { Errors = ["e1"], Details = ["d1"] };
        var second = new ValidationReport { Warnings = ["w1"], Details = ["d2"] };

        var merged = ValidationReport.Merge([first, second]);

        Assert.Equal(["e1"], merged.Errors);
        Assert.Equal(["w1"], merged.Warnings);
        Assert.Equal(["d1", "d2"], merged.Details);
        Assert.False(merged.Succeeded);
    }
}
