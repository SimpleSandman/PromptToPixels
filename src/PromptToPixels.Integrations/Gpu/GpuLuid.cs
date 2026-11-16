using System.Globalization;

namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// A Windows adapter LUID (locally unique identifier), as found in GPU performance counter instance names.
/// </summary>
/// <remarks>
/// A LUID is unique only until the next reboot or driver reset, and is not stable across them. On the
/// developer's machine one GPU showed 0x0001784c in an earlier session and 0x00017eb1 today. So no LUID
/// is ever hard-coded in this code base. <see cref="GpuAdapterSelector"/> chooses which adapter to read,
/// at run time from live data.
/// </remarks>
/// <param name="High">The high 32 bits (the first hex group in the instance name).</param>
/// <param name="Low">The low 32 bits (the second hex group).</param>
public readonly record struct GpuLuid(uint High, uint Low)
{
    /// <summary>
    /// Formats the LUID the way Windows writes it in counter instance names: lowercase, zero-padded
    /// 8-digit hex groups, e.g. "0x00000000_0x00017eb1".
    /// </summary>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{High:x8}_0x{Low:x8}");
    }
}