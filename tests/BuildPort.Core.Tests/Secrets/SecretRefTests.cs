using BuildPort.Core.Secrets;
using Xunit;

namespace BuildPort.Core.Tests.Secrets;

public sealed class SecretRefTests
{
    [Fact]
    public void TryParse_KeystoreReference_ParsesKindAndKey()
    {
        var success = SecretRef.TryParse("keystore:a/b", out var secretRef, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.Equal(new SecretRef(SecretRefKind.Keystore, "a/b"), secretRef);
    }

    [Fact]
    public void TryParse_EnvironmentReference_ParsesKindAndKey()
    {
        var success = SecretRef.TryParse("env:FOO", out var secretRef, out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.Equal(new SecretRef(SecretRefKind.Environment, "FOO"), secretRef);
    }

    [Fact]
    public void TryParse_EmptyString_FailsWithError()
    {
        var success = SecretRef.TryParse(string.Empty, out var secretRef, out var error);

        Assert.False(success);
        Assert.Null(secretRef);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryParse_NoRecognizedPrefix_FailsWithError()
    {
        var success = SecretRef.TryParse("just-a-token", out var secretRef, out var error);

        Assert.False(success);
        Assert.Null(secretRef);
        Assert.NotNull(error);
        Assert.Contains("keystore:", error!);
        Assert.Contains("env:", error!);
    }

    [Fact]
    public void TryParse_KeystorePrefixWithoutKey_FailsWithError()
    {
        var success = SecretRef.TryParse("keystore:", out var secretRef, out var error);

        Assert.False(success);
        Assert.Null(secretRef);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryParse_EnvironmentPrefixWithoutKey_FailsWithError()
    {
        var success = SecretRef.TryParse("env:", out var secretRef, out var error);

        Assert.False(success);
        Assert.Null(secretRef);
        Assert.NotNull(error);
    }
}
