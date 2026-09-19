using Xunit;

namespace BuildPort.Core.Tests.Secrets;

/// <summary>
/// A <see cref="FactAttribute"/> that skips itself on any OS other than Windows. Used for tests
/// that exercise real DPAPI/file-system behavior, which can't run on macOS or Linux CI agents.
/// </summary>
public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Requires Windows (DPAPI-backed secret store).";
        }
    }
}
