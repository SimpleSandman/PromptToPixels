using System.Diagnostics;
using System.Runtime.Versioning;

namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Reads the Windows "GPU Adapter Memory" performance counters with one <see cref="PerformanceCounterCategory.ReadCategory"/> call.
/// </summary>
/// <remarks>
/// <para>
/// One call returns "Dedicated Usage" and "Shared Usage" for every instance from the same read, so the two lists
/// describe the same moment. This class only reads. It does no filtering, summing, or selection; that is
/// <see cref="GpuAdapterSelector"/>'s job, which is tested on any operating system.
/// </para>
/// <para>
/// In a probe on the developer's machine, the dictionary keys of the returned collections were lower case, while
/// <see cref="InstanceDataCollection.CounterName"/> and <see cref="InstanceData.InstanceName"/> kept their real case. So
/// a counter is found by its <c>CounterName</c>, ignoring case, and instance names are taken from <c>InstanceName</c>.
/// That probe ran on .NET Framework; the live test in the test project checks the same contract on .NET 10.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsGpuCounterSource : IGpuCounterSource
{
    private const string CategoryName = "GPU Adapter Memory";

    /// <inheritdoc/>
    /// <exception cref="GpuCounterDataException">The category does not exist, or it has no "Dedicated Usage" or "Shared Usage" counter.</exception>
    public GpuCounterSnapshot Read()
    {
        if (!PerformanceCounterCategory.Exists(CategoryName))
        {
            throw new GpuCounterDataException($"The performance counter category \"{CategoryName}\" does not exist on this machine.");
        }

        InstanceDataCollectionCollection category = new PerformanceCounterCategory(CategoryName).ReadCategory();

        InstanceDataCollection dedicated = FindCounter(category, GpuCounterSnapshot.DedicatedUsageCounter);
        InstanceDataCollection shared = FindCounter(category, GpuCounterSnapshot.SharedUsageCounter);

        return new GpuCounterSnapshot(ToReadings(dedicated), ToReadings(shared));
    }

    // Matches CounterName, ignoring case, instead of looking up the dictionary key, because the probe saw lower-case
    // keys. A missing counter throws, naming it, rather than returning an empty list that would look like no adapters.
    private static InstanceDataCollection FindCounter(InstanceDataCollectionCollection category, string counterName)
    {
        foreach (InstanceDataCollection counter in category.Values)
        {
            if (string.Equals(counter.CounterName, counterName, StringComparison.OrdinalIgnoreCase))
            {
                return counter;
            }
        }

        throw new GpuCounterDataException($"The performance counter category \"{CategoryName}\" has no counter named \"{counterName}\".");
    }

    // Each instance's real-case name and its raw value. For these counters the probe saw RawValue as the number of bytes.
    private static List<KeyValuePair<string, long>> ToReadings(InstanceDataCollection counter)
    {
        List<KeyValuePair<string, long>> readings = new(counter.Count);
        foreach (InstanceData instance in counter.Values)
        {
            readings.Add(new KeyValuePair<string, long>(instance.InstanceName, instance.RawValue));
        }

        return readings;
    }
}
