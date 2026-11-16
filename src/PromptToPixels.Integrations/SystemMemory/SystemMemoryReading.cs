namespace PromptToPixels.Integrations.SystemMemory;

/// <summary>
/// Total and available physical memory (system RAM) in bytes, and the memory in use derived from them.
/// </summary>
/// <remarks>
/// "Used" means total minus available physical memory. In one sample on the developer's machine it read about 0.1 GB
/// above Task Manager's "In use" figure at the same moment; the reason was not established. The rules are checked in
/// the constructor and the properties have no <c>init</c> accessor, so a <c>with</c> expression cannot produce an
/// invalid reading.
/// </remarks>
public sealed record SystemMemoryReading
{
    /// <summary>Creates a reading from total and available physical memory.</summary>
    /// <param name="totalBytes">Total physical memory in bytes. Must be greater than zero.</param>
    /// <param name="availableBytes">Available physical memory in bytes. Must be from zero to <paramref name="totalBytes"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="totalBytes"/> is zero or negative, or <paramref name="availableBytes"/> is negative or greater
    /// than <paramref name="totalBytes"/>. The exception names the parameter.
    /// </exception>
    public SystemMemoryReading(long totalBytes, long availableBytes)
    {
        // A machine with no RAM, negative free memory, or more free memory than it has is a broken read. Failing here
        // keeps a bad number from reaching a threshold check.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(availableBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(availableBytes, totalBytes);

        TotalBytes = totalBytes;
        AvailableBytes = availableBytes;
    }

    /// <summary>Total physical memory in bytes.</summary>
    public long TotalBytes { get; }

    /// <summary>Available physical memory in bytes.</summary>
    public long AvailableBytes { get; }

    /// <summary>Physical memory in use: <see cref="TotalBytes"/> minus <see cref="AvailableBytes"/>.</summary>
    public long UsedBytes => TotalBytes - AvailableBytes;
}
