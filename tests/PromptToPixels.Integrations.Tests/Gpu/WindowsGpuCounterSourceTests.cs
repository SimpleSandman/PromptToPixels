using System.Diagnostics;
using System.Runtime.Versioning;

using PromptToPixels.Integrations.Gpu;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// A live test of WindowsGpuCounterSource: it reads the real "GPU Adapter Memory" counters of the machine running the
/// tests. It is skipped off Windows, and skips itself on a Windows machine without that counter category.
/// </summary>
/// <remarks>
/// Interview angle: an honest integration test against data that changes on every run. The values depend on what the
/// GPU is doing, so the test asserts the contract the selector relies on, never exact numbers: at least one dedicated
/// entry, every instance name in the strict format, no negative value, and the same instances in both lists. The
/// probe behind this class ran on .NET Framework, so this test is also the first check of the package on .NET 10. It
/// only reads counters; it creates, writes, and deletes nothing.
/// </remarks>
public class WindowsGpuCounterSourceTests
{
    /// <summary>The skip condition xUnit reads by name through SkipUnless.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    // Proves the real counters, read through the package on .NET 10, meet the selector's contract: dedicated usage is
    // not empty, every name in both lists parses as an adapter instance name, no value is negative, and both lists hold
    // the same set of instance names. Exact values are never asserted, because they change from run to run.
    [Fact(Skip = "Reads Windows performance counters, which exist only on Windows.", SkipUnless = nameof(IsWindows))]
    [SupportedOSPlatform("windows")]
    public void Read_LiveCounters_MeetsSelectorContract()
    {
        Assert.SkipUnless(
            PerformanceCounterCategory.Exists("GPU Adapter Memory"),
            "This machine has no \"GPU Adapter Memory\" performance counter category.");

        GpuCounterSnapshot snapshot = new WindowsGpuCounterSource().Read();

        Assert.NotEmpty(snapshot.DedicatedUsage);

        foreach ((string instanceName, long value) in snapshot.DedicatedUsage.Concat(snapshot.SharedUsage))
        {
            // Parse throws FormatException, naming the instance, if a name is not in the strict adapter format.
            _ = GpuCounterInstanceName.Parse(instanceName);
            Assert.True(value >= 0, $"Instance \"{instanceName}\" has the negative value {value}.");
        }

        // Compared as sorted, distinct sets with ordinal comparison, so the order the counters listed them in does not
        // matter but letter case does.
        string[] dedicatedNames = InstanceNames(snapshot.DedicatedUsage);
        string[] sharedNames = InstanceNames(snapshot.SharedUsage);
        Assert.Equal(dedicatedNames, sharedNames);
    }

    // The distinct instance names of one list, sorted ordinally.
    private static string[] InstanceNames(IReadOnlyList<KeyValuePair<string, long>> readings)
    {
        return readings
            .Select(reading => reading.Key)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
