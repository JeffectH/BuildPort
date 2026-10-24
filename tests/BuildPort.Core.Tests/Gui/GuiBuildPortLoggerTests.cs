using BuildPort.Core.Diagnostics;
using BuildPort.Gui.Services;
using Xunit;

namespace BuildPort.Core.Tests.Gui;

public sealed class GuiBuildPortLoggerTests
{
    [Fact]
    public void Log_RegisteredSecretInMessage_NeverReachesLineLoggedUnredacted()
    {
        const string secret = "super-secret-token-value";
        var redactor = new SecretRedactor();
        redactor.Register(secret);

        var logger = new GuiBuildPortLogger(redactor);
        string? captured = null;
        logger.LineLogged += (_, text) => captured = text;

        logger.Log(LogLevel.Info, $"Authentication failed with token {secret}.");

        Assert.NotNull(captured);
        Assert.DoesNotContain(secret, captured, StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Placeholder, captured, StringComparison.Ordinal);
    }

    [Fact]
    public void Log_NoSecretRegistered_PassesMessageThroughUnchanged()
    {
        var redactor = new SecretRedactor();
        var logger = new GuiBuildPortLogger(redactor);
        string? captured = null;
        logger.LineLogged += (_, text) => captured = text;

        logger.Log(LogLevel.Info, "Plain status line.");

        Assert.Equal("Plain status line.", captured);
    }
}
