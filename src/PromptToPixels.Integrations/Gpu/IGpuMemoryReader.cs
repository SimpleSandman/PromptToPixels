namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// The public operation of <see cref="GpuMemoryReader"/>, as a test seam.
/// </summary>
/// <remarks>
/// Code that samples GPU memory depends on this interface so its own tests can return chosen readings instead of
/// building counter snapshots. <see cref="GpuMemoryReader"/> is the implementation, and its members carry the detailed
/// docs: how the adapter is chosen and the exceptions.
/// </remarks>
public interface IGpuMemoryReader
{
    /// <summary>Reads the dedicated and shared GPU memory in use on the one adapter in use.</summary>
    GpuMemoryReading Read();
}
