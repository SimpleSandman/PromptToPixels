namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Reads the GPU memory in use on the adapter that is really in use: one counter read, then
/// <see cref="GpuAdapterSelector.Select"/>.
/// </summary>
/// <remarks>
/// Nothing is cached between calls, so every <see cref="Read"/> reflects the counters at that moment. The counters come
/// from an <see cref="IGpuCounterSource"/>, so this class is tested with a fake source on any operating system. Use
/// <see cref="GpuCounterSources.CreateForCurrentPlatform"/> for the real one. It implements
/// <see cref="IGpuMemoryReader"/>, the test seam for code that calls it.
/// </remarks>
public sealed class GpuMemoryReader : IGpuMemoryReader
{
    /// <summary>
    /// The default floor, 256 MiB. An adapter whose dedicated usage is not above it does not count as in use.
    /// </summary>
    /// <remarks>
    /// On the developer's machine a second adapter is listed beside the GPU. It read 0 bytes of dedicated memory in every
    /// capture, and the floor keeps it from counting as in use if it ever reports a small non-zero value.
    /// </remarks>
    public const long DefaultMinimumDedicatedBytes = 268_435_456;

    private readonly IGpuCounterSource _source;
    private readonly long _minimumDedicatedBytes;

    /// <summary>Creates a reader over <paramref name="source"/> with the given floor.</summary>
    /// <param name="source">Reads the raw counters.</param>
    /// <param name="minimumDedicatedBytes">The floor passed to <see cref="GpuAdapterSelector.Select"/>. Zero is allowed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumDedicatedBytes"/> is negative.</exception>
    public GpuMemoryReader(IGpuCounterSource source, long minimumDedicatedBytes = DefaultMinimumDedicatedBytes)
    {
        // Checked here, so a bad setting fails when the reader is built rather than on the first read.
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumDedicatedBytes);

        _source = source;
        _minimumDedicatedBytes = minimumDedicatedBytes;
    }

    /// <summary>Reads the counters once and returns the reading of the one adapter in use.</summary>
    /// <returns>The chosen adapter's LUID, dedicated bytes, and shared bytes.</returns>
    /// <exception cref="GpuCounterDataException">The counter data cannot give one adapter reading.</exception>
    /// <exception cref="FormatException">An instance name is malformed.</exception>
    public GpuMemoryReading Read()
    {
        return GpuAdapterSelector.Select(_source.Read(), _minimumDedicatedBytes);
    }
}
