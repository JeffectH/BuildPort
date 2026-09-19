using BuildPort.Cli.Diagnostics;
using BuildPort.Core.Diagnostics;
using Xunit;

namespace BuildPort.Core.Tests.Cli;

public sealed class ConsoleLoggerTests
{
    [Fact]
    public void Log_MessageContainsARegisteredSecret_NeverReachesTheOutputWriter()
    {
        const string secret = "super-secret-token-value";
        var redactor = new SecretRedactor();
        redactor.Register(secret);

        var output = new StringWriter();
        var error = new StringWriter();
        var logger = new ConsoleLogger(redactor, verbose: true, useColor: false, output, error);

        logger.Info($"Authenticated with token {secret}.");

        Assert.DoesNotContain(secret, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, error.ToString(), StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Placeholder, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Log_SecretRegisteredAfterFirstLine_StillRedactsALaterLineThatRepeatsIt()
    {
        const string secret = "another-secret-value-1234";
        var redactor = new SecretRedactor();
        var output = new StringWriter();
        var logger = new ConsoleLogger(redactor, verbose: true, useColor: false, output, new StringWriter());

        logger.Info("Starting up.");
        redactor.Register(secret);
        logger.Info($"token={secret}");

        Assert.DoesNotContain(secret, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Log_DebugWithoutVerbose_IsSuppressed()
    {
        var output = new StringWriter();
        var logger = new ConsoleLogger(new SecretRedactor(), verbose: false, useColor: false, output, new StringWriter());

        logger.Debug("internal detail");

        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public void Log_DebugWithVerbose_IsPrinted()
    {
        var output = new StringWriter();
        var logger = new ConsoleLogger(new SecretRedactor(), verbose: true, useColor: false, output, new StringWriter());

        logger.Debug("internal detail");

        Assert.Contains("internal detail", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Log_ErrorLevel_GoesToTheErrorWriterNotOutput()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var logger = new ConsoleLogger(new SecretRedactor(), verbose: true, useColor: false, output, error);

        logger.Error("something broke");

        Assert.Contains("something broke", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("something broke", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, false)] // --no-color flag alone disables color
    [InlineData(false, true, false)] // NO_COLOR set disables color regardless of value
    [InlineData(false, false, true)] // neither set: color stays on
    public void ShouldUseColor_RespectsFlagAndEnvironmentVariable(bool noColorFlag, bool setEnvVar, bool expected)
    {
        var previous = Environment.GetEnvironmentVariable("NO_COLOR");
        try
        {
            Environment.SetEnvironmentVariable("NO_COLOR", setEnvVar ? "1" : null);
            Assert.Equal(expected, ConsoleLogger.ShouldUseColor(noColorFlag));
        }
        finally
        {
            Environment.SetEnvironmentVariable("NO_COLOR", previous);
        }
    }
}
