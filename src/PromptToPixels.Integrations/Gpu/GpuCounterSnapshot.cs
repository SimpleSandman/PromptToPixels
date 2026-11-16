namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// The raw "Dedicated Usage" and "Shared Usage" values of the Windows "GPU Adapter Memory" counters, as one read of the
/// category returned them.
/// </summary>
/// <remarks>
/// Each pair is an instance name (such as <c>luid_0x00000000_0x00017D23_phys_0</c>) and its value in bytes. Nothing is
/// filtered, summed, or chosen here: <see cref="GpuAdapterSelector"/> does that, so the rules can be tested with
/// hand-built snapshots on any operating system. Both lists come from the same read, so they describe the same moment.
/// </remarks>
/// <param name="DedicatedUsage">Every instance's "Dedicated Usage" value, in bytes.</param>
/// <param name="SharedUsage">Every instance's "Shared Usage" value, in bytes.</param>
public sealed record GpuCounterSnapshot(
    IReadOnlyList<KeyValuePair<string, long>> DedicatedUsage,
    IReadOnlyList<KeyValuePair<string, long>> SharedUsage)
{
    // The counter names as Windows spells them. The selector's messages and the Windows source share these, so a
    // message always names the counter the value came from.
    internal const string DedicatedUsageCounter = "Dedicated Usage";
    internal const string SharedUsageCounter = "Shared Usage";
}
