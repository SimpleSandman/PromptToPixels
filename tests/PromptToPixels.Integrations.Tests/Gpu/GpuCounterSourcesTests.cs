using System.Runtime.Versioning;

using PromptToPixels.Integrations.Gpu;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// Tests GpuCounterSources.CreateForCurrentPlatform on each kind of operating system. One test runs only on Windows and
/// the other only off Windows; xUnit reports the other one as skipped, with its reason.
/// </summary>
/// <remarks>
/// Interview angle: one net10.0 build, two behaviors chosen at run time. The factory is the only place that decides
/// which reader exists, so these tests pin both outcomes: the Windows source on Windows, and an exact
/// PlatformNotSupportedException everywhere else. The skip conditions use xUnit v3's SkipUnless and SkipWhen, so a test
/// that cannot apply shows up as skipped instead of passing without checking anything.
/// </remarks>
public class GpuCounterSourcesTests
{
    /// <summary>The skip condition xUnit reads by name through SkipUnless and SkipWhen.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    // Proves the factory returns the Windows counter source on Windows. The attribute tells the platform analyzer that
    // this test only runs there, so naming the Windows-only type needs no suppression.
    [Fact(Skip = "Runs only on Windows, where the factory returns WindowsGpuCounterSource.", SkipUnless = nameof(IsWindows))]
    [SupportedOSPlatform("windows")]
    public void CreateForCurrentPlatform_OnWindows_ReturnsWindowsGpuCounterSource()
    {
        Assert.IsType<WindowsGpuCounterSource>(GpuCounterSources.CreateForCurrentPlatform());
    }

    // Proves that off Windows the factory throws PlatformNotSupportedException with the exact message, instead of
    // returning a source that would fail on its first read.
    [Fact(Skip = "Runs only off Windows, where no GPU counter source is implemented.", SkipWhen = nameof(IsWindows))]
    public void CreateForCurrentPlatform_OffWindows_ThrowsPlatformNotSupportedException()
    {
        PlatformNotSupportedException ex = Assert.Throws<PlatformNotSupportedException>(GpuCounterSources.CreateForCurrentPlatform);

        Assert.Equal("Reading GPU adapter memory is only implemented for Windows.", ex.Message);
    }
}
