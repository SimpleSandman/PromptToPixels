namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Reads the "GPU Adapter Memory" counters once and returns their raw values.
/// </summary>
/// <remarks>
/// This is the seam between the adapter rules and the operating system. <see cref="GpuMemoryReader"/> is tested with a
/// fake source that returns hand-built snapshots, so its logic runs on any operating system.
/// <see cref="WindowsGpuCounterSource"/> is the real implementation, and
/// <see cref="GpuCounterSources.CreateForCurrentPlatform"/> picks it at run time.
/// </remarks>
public interface IGpuCounterSource
{
    /// <summary>Reads the dedicated and shared usage of every counter instance, in one read.</summary>
    /// <returns>The raw values, with no filtering, summing, or selection.</returns>
    GpuCounterSnapshot Read();
}
