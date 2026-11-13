using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// A parsed instance name from the Windows "GPU Adapter Memory" performance counters,
/// e.g. "luid_0x00000000_0x00017eb1_phys_0".
/// </summary>
/// <remarks>
/// One adapter (LUID) can show up as several physical-adapter instances (phys_0, phys_1, ...), for example with
/// linked GPUs. Its real usage is the sum across them, which <see cref="SumByLuid"/> computes.
/// Parsing is strict: anything that isn't exactly this format is rejected, so GPU Engine counter names
/// or other unexpected names can't be miscounted as adapter memory.
/// </remarks>
/// <param name="Luid">The adapter LUID. Not stable across reboots; see <see cref="GpuLuid"/>.</param>
/// <param name="Phys">The physical adapter index within that LUID.</param>
public readonly partial record struct GpuCounterInstanceName(GpuLuid Luid, int Phys)
{
    /// <summary>Parses an instance name, or throws <see cref="FormatException"/> if it isn't one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="instanceName"/> is null.</exception>
    /// <exception cref="FormatException">The name doesn't match the format, including a phys index that doesn't fit in an int.</exception>
    public static GpuCounterInstanceName Parse(string instanceName)
    {
        ArgumentNullException.ThrowIfNull(instanceName);

        if (TryParse(instanceName, out GpuCounterInstanceName result))
        {
            return result;
        }

        throw new FormatException(
            $"\"{instanceName}\" is not a GPU Adapter Memory instance name. Expected luid_0x<8 hex>_0x<8 hex>_phys_<index>.");
    }

    /// <summary>
    /// Tries to parse an instance name. Returns false for null, malformed names, or a phys index too large
    /// for an int. Never throws.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? instanceName, out GpuCounterInstanceName result)
    {
        result = default;
        if (instanceName is null)
        {
            return false;
        }

        Match match = InstanceNamePattern().Match(instanceName);
        if (!match.Success)
        {
            return false;
        }

        // Exactly 8 hex digits always fit in a uint, so these parses can't fail once the regex has matched.
        uint high = uint.Parse(match.Groups[1].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        uint low = uint.Parse(match.Groups[2].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        // The phys index has unbounded length in the regex. TryParse turns an oversized value into "false"
        // instead of an OverflowException, so Parse can report it as a FormatException like any other bad name.
        if (!int.TryParse(match.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int phys))
        {
            return false;
        }

        result = new GpuCounterInstanceName(new GpuLuid(high, low), phys);
        return true;
    }

    /// <summary>
    /// Sums counter readings (e.g. "Dedicated Usage" in bytes) per adapter LUID, across its phys instances.
    /// </summary>
    /// <exception cref="FormatException">
    /// An instance name is malformed. It throws instead of skipping the name, because silently dropping a counter would under-report VRAM use.
    /// </exception>
    public static IReadOnlyDictionary<GpuLuid, long> SumByLuid(IEnumerable<KeyValuePair<string, long>> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);

        Dictionary<GpuLuid, long> totals = [];
        foreach ((string instanceName, long value) in readings)
        {
            GpuLuid luid = Parse(instanceName).Luid;
            totals[luid] = totals.GetValueOrDefault(luid) + value;
        }

        return totals;
    }

    // [0-9] instead of \d, because \d also matches non-ASCII digits like Arabic-Indic numerals.
    // \z instead of $, because $ also matches before a trailing newline. Hex is case-insensitive:
    // Windows writes it lowercase, but uppercase is still the same LUID.
    [GeneratedRegex(@"^luid_0x([0-9A-Fa-f]{8})_0x([0-9A-Fa-f]{8})_phys_([0-9]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceNamePattern();
}