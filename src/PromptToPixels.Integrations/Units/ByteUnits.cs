using System.Globalization;

namespace PromptToPixels.Integrations.Units;

/// <summary>
/// Converts between bytes and gigabytes for the measurement harness.
/// </summary>
/// <remarks>
/// The harness stores every memory reading and limit as a whole number of bytes (<see cref="long"/>),
/// so threshold checks compare integers exactly with no floating-point tolerance.
/// GB values appear only at the edges: limits written in GB are converted once, and readings are
/// shown in GB for CSV output and messages.
///
/// "GB" here means binary gigabytes: 1 GB = 1024^3 bytes. The thresholds were taken from Windows
/// Task Manager, which labels binary units as "GB". Using 10^9 would put every limit about 7% off.
/// </remarks>
public static class ByteUnits
{
    /// <summary>Bytes in one binary gigabyte (1024^3 = 2^30).</summary>
    public const long BytesPerGb = 1L << 30;

    /// <summary>
    /// Converts a GB value to bytes, rounded to the nearest byte.
    /// </summary>
    /// <remarks>
    /// Multiplying by 2^30 only changes a double's exponent, so it adds no error. The one rounding
    /// step is the final conversion to a whole byte, which rounds to the nearest byte with ties away from zero
    /// (<see cref="MidpointRounding.AwayFromZero"/>), so 2.5 bytes becomes 3. Default limits such as
    /// 5.5 GB are already whole byte counts and convert exactly.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="gb"/> is negative, NaN, infinite, or too large for a <see cref="long"/> byte count.
    /// </exception>
    public static long FromGb(double gb)
    {
        // A negative or non-finite limit is a configuration bug. Fail instead of comparing against garbage.
        if (!double.IsFinite(gb) || gb < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gb), gb, "GB value must be a finite, non-negative number.");
        }

        double bytes = Math.Round(gb * BytesPerGb, MidpointRounding.AwayFromZero);

        // 2^63 is the first double that no longer fits in a long. Casting it would give an undefined value instead of throwing.
        if (bytes >= 9223372036854775808.0)
        {
            throw new ArgumentOutOfRangeException(nameof(gb), gb, "GB value is too large to represent as a byte count.");
        }

        return (long)bytes;
    }

    /// <summary>Converts a byte count to binary GB, for display only. Never compare thresholds with the result.</summary>
    public static double ToGb(long bytes)
    {
        return (double)bytes / BytesPerGb;
    }

    /// <summary>
    /// Formats a byte count as GB with three decimals in the invariant culture, e.g. "5.500".
    /// </summary>
    /// <remarks>
    /// Invariant culture keeps "." as the decimal separator on every machine, such as de-DE,
    /// so CSV files and messages read the same everywhere.
    /// </remarks>
    public static string FormatGb(long bytes)
    {
        return ToGb(bytes).ToString("0.000", CultureInfo.InvariantCulture);
    }
}