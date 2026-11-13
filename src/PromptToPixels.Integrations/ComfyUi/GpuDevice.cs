using PromptToPixels.Integrations.Units;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// One GPU device as ComfyUI's GET /system_stats reports it.
/// </summary>
/// <param name="Name">Device name, e.g. "cuda:0 AMD Radeon RX 9070 XT : native". ROCm builds of PyTorch use the cuda name too.</param>
/// <param name="VramTotalBytes">Total VRAM in bytes (<c>vram_total</c>).</param>
/// <param name="VramFreeBytes">Free VRAM in bytes (<c>vram_free</c>) when the request was made.</param>
public sealed record GpuDevice(string Name, long VramTotalBytes, long VramFreeBytes)
{
    /// <summary>Total VRAM in binary GB (1024^3 bytes), matching Task Manager. For display only.</summary>
    public double VramTotalGb => ByteUnits.ToGb(VramTotalBytes);

    /// <summary>Free VRAM in binary GB (1024^3 bytes), matching Task Manager. For display only.</summary>
    public double VramFreeGb => ByteUnits.ToGb(VramFreeBytes);
}