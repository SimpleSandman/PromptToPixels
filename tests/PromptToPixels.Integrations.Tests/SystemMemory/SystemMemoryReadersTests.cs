using System.Runtime.Versioning;

using PromptToPixels.Integrations.SystemMemory;

using Xunit;

namespace PromptToPixels.Integrations.Tests.SystemMemory;

/// <summary>
/// Tests SystemMemoryReaders.CreateForCurrentPlatform on each kind of operating system. One test runs only on Windows
/// and the other only off Windows; xUnit reports the other one as skipped, with its reason.
/// </summary>
/// <remarks>
/// Interview angle: the same run-time platform choice as the GPU factory, pinned the same way. On Windows the factory
/// returns the Windows reader; anywhere else it throws an exact PlatformNotSupportedException. SkipUnless and SkipWhen
/// make the test that cannot apply show up as skipped instead of passing without checking anything.
/// </remarks>
public class SystemMemoryReadersTests
{
    /// <summary>The skip condition xUnit reads by name through SkipUnless and SkipWhen.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    // Proves the factory returns the Windows reader on Windows. The attribute tells the platform analyzer that this test
    // only runs there, so naming the Windows-only type needs no suppression.
    [Fact(Skip = "Runs only on Windows, where the factory returns WindowsSystemMemoryReader.", SkipUnless = nameof(IsWindows))]
    [SupportedOSPlatform("windows")]
    public void CreateForCurrentPlatform_OnWindows_ReturnsWindowsSystemMemoryReader()
    {
        Assert.IsType<WindowsSystemMemoryReader>(SystemMemoryReaders.CreateForCurrentPlatform());
    }

    // Proves that off Windows the factory throws PlatformNotSupportedException with the exact message, instead of
    // returning a reader that would fail on its first read.
    [Fact(Skip = "Runs only off Windows, where no system memory reader is implemented.", SkipWhen = nameof(IsWindows))]
    public void CreateForCurrentPlatform_OffWindows_ThrowsPlatformNotSupportedException()
    {
        PlatformNotSupportedException ex = Assert.Throws<PlatformNotSupportedException>(SystemMemoryReaders.CreateForCurrentPlatform);

        Assert.Equal("Reading system memory is only implemented for Windows.", ex.Message);
    }
}
