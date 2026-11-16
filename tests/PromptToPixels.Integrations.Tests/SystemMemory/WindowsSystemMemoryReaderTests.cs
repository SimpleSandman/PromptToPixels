using System.Runtime.Versioning;

using PromptToPixels.Integrations.SystemMemory;

using Xunit;

namespace PromptToPixels.Integrations.Tests.SystemMemory;

/// <summary>
/// A live test of WindowsSystemMemoryReader: it calls the real <c>GlobalMemoryStatusEx</c> on the machine running the
/// tests. It is skipped off Windows.
/// </summary>
/// <remarks>
/// Interview angle: checking hand-declared interop against the real function. The structure layout is written by hand,
/// so a wrong field order or size would read other fields' values into total and available memory. The test cannot
/// know the machine's exact RAM, so it asserts bounds that a correct read always meets and a misread is likely to miss.
/// </remarks>
public class WindowsSystemMemoryReaderTests
{
    // 1 GiB. Any machine that builds and tests this repository has at least this much physical memory.
    private const long OneGib = 1_073_741_824L;

    /// <summary>The skip condition xUnit reads by name through SkipUnless.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    // Proves the call succeeds and its numbers are plausible: total at least 1 GiB, available from 0 to total, and used
    // equal to total minus available. Exact values are never asserted, because they change from run to run.
    [Fact(Skip = "Calls the Win32 function GlobalMemoryStatusEx, which exists only on Windows.", SkipUnless = nameof(IsWindows))]
    [SupportedOSPlatform("windows")]
    public void Read_LiveMachine_ReturnsPlausibleReading()
    {
        SystemMemoryReading reading = new WindowsSystemMemoryReader().Read();

        Assert.InRange(reading.TotalBytes, OneGib, long.MaxValue);
        Assert.InRange(reading.AvailableBytes, 0L, reading.TotalBytes);
        Assert.Equal(reading.TotalBytes - reading.AvailableBytes, reading.UsedBytes);
    }
}
