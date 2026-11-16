using System.Globalization;

namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Chooses the one GPU adapter that is really in use from a counter snapshot, and returns its dedicated and shared
/// memory in bytes.
/// </summary>
/// <remarks>
/// <para>
/// The counters list every adapter, not only the GPU doing the work. On the developer's machine a second adapter was
/// listed beside the GPU. It read 0 bytes of dedicated memory in every capture. The floor exists in case it ever
/// reports a small non-zero value. So an adapter counts as in use only when its
/// dedicated sum is strictly greater than a floor, and exactly one adapter must pass. None or several is an error,
/// never a guess. No LUID is ever hard-coded, because a LUID changes between boots (see <see cref="GpuLuid"/>).
/// </para>
/// <para>
/// This is plain code with no Windows calls, so every rule is tested on any operating system with hand-built
/// snapshots. Messages format numbers with the invariant culture and list adapters in a fixed order, so the text is
/// the same on every run and every machine.
/// </para>
/// </remarks>
public static class GpuAdapterSelector
{
    /// <summary>Chooses the adapter in use and returns its reading.</summary>
    /// <param name="snapshot">One read of the dedicated and shared usage counters.</param>
    /// <param name="minimumDedicatedBytes">
    /// The floor. An adapter qualifies only when its dedicated sum is strictly greater than this. Zero is allowed.
    /// </param>
    /// <returns>The one qualifying adapter's LUID, dedicated sum, and shared sum.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="snapshot"/>, its <see cref="GpuCounterSnapshot.DedicatedUsage"/>, or its
    /// <see cref="GpuCounterSnapshot.SharedUsage"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumDedicatedBytes"/> is negative.</exception>
    /// <exception cref="GpuCounterDataException">
    /// A value is negative, no adapter or more than one adapter qualifies, or the qualifying adapter has no shared value.
    /// </exception>
    /// <exception cref="FormatException">An instance name is malformed, as <see cref="GpuCounterInstanceName.SumByLuid"/> reports it.</exception>
    public static GpuMemoryReading Select(GpuCounterSnapshot snapshot, long minimumDedicatedBytes)
    {
        // The ThrowIfNull helpers take the parameter name from the argument expression, so a null list is reported as
        // "snapshot.DedicatedUsage" or "snapshot.SharedUsage".
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.DedicatedUsage);
        ArgumentNullException.ThrowIfNull(snapshot.SharedUsage);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumDedicatedBytes);

        // A byte count below zero is a broken read, not a small value. It is rejected before any summing, so it can
        // never cancel out a positive value of the same adapter.
        ThrowIfAnyNegative(snapshot.DedicatedUsage, GpuCounterSnapshot.DedicatedUsageCounter);
        ThrowIfAnyNegative(snapshot.SharedUsage, GpuCounterSnapshot.SharedUsageCounter);

        // Summed per LUID across phys instances. A malformed name throws FormatException from SumByLuid, unwrapped.
        IReadOnlyDictionary<GpuLuid, long> dedicated = GpuCounterInstanceName.SumByLuid(snapshot.DedicatedUsage);
        IReadOnlyDictionary<GpuLuid, long> shared = GpuCounterInstanceName.SumByLuid(snapshot.SharedUsage);

        // Strictly greater: an adapter sitting exactly at the floor does not qualify.
        List<KeyValuePair<GpuLuid, long>> qualifying = dedicated
            .Where(adapter => adapter.Value > minimumDedicatedBytes)
            .ToList();

        if (qualifying.Count == 0)
        {
            throw new GpuCounterDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"No GPU adapter has more than {minimumDedicatedBytes} bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: {DescribeAdapters(dedicated)}."));
        }

        if (qualifying.Count > 1)
        {
            throw new GpuCounterDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"More than one GPU adapter has more than {minimumDedicatedBytes} bytes of dedicated memory in use, so the adapter in use cannot be chosen. Adapters seen: {DescribeAdapters(dedicated)}."));
        }

        (GpuLuid luid, long dedicatedBytes) = qualifying[0];

        // A missing shared value is never read as zero: zero is a real reading, and a missing one means the snapshot
        // does not describe this adapter completely. Shared values of other adapters are not looked at.
        if (!shared.TryGetValue(luid, out long sharedBytes))
        {
            throw new GpuCounterDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"GPU adapter {luid} has {dedicatedBytes} bytes of dedicated memory in use but no \"{GpuCounterSnapshot.SharedUsageCounter}\" value."));
        }

        return new GpuMemoryReading(luid, dedicatedBytes, sharedBytes);
    }

    // Throws on the first negative value, naming the counter and the instance it came from.
    private static void ThrowIfAnyNegative(IReadOnlyList<KeyValuePair<string, long>> readings, string counterName)
    {
        foreach ((string instanceName, long value) in readings)
        {
            if (value < 0)
            {
                throw new GpuCounterDataException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"GPU counter \"{counterName}\" reported a negative value for instance \"{instanceName}\": {value}."));
            }
        }
    }

    // Every adapter seen as "<LUID>=<dedicated bytes>", ordered by High and then Low so the text does not depend on the
    // order the counters listed them in, or "none" when no adapter was seen.
    private static string DescribeAdapters(IReadOnlyDictionary<GpuLuid, long> dedicated)
    {
        if (dedicated.Count == 0)
        {
            return "none";
        }

        return string.Join(
            ", ",
            dedicated
                .OrderBy(adapter => adapter.Key.High)
                .ThenBy(adapter => adapter.Key.Low)
                .Select(adapter => string.Create(CultureInfo.InvariantCulture, $"{adapter.Key}={adapter.Value}")));
    }
}
