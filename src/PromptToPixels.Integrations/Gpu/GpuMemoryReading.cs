namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// The GPU memory in use on the one adapter that <see cref="GpuAdapterSelector"/> chose.
/// </summary>
/// <param name="Luid">The chosen adapter. Not stable across reboots; see <see cref="GpuLuid"/>.</param>
/// <param name="DedicatedBytes">"Dedicated Usage" summed over the adapter's phys instances, in bytes.</param>
/// <param name="SharedBytes">"Shared Usage" summed over the adapter's phys instances, in bytes.</param>
public sealed record GpuMemoryReading(GpuLuid Luid, long DedicatedBytes, long SharedBytes);
