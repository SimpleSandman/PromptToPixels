using System.Globalization;

using PromptToPixels.Integrations.Units;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Units;

/// <summary>
/// Tests ByteUnits, the one place where GB and bytes are converted. Every threshold and CSV
/// value goes through it, so a wrong unit or rounding rule here would quietly skew the whole harness.
/// </summary>
/// <remarks>
/// Interview angle: why store memory as integer bytes instead of double GB? Because inclusive limits
/// then compare exactly, with no epsilon. This class shows that the one lossy step, GB to bytes, is
/// deliberate: binary units to match Task Manager, nearest-byte rounding with a stated tie rule,
/// and bad input rejected instead of silently cast.
/// </remarks>
public class ByteUnitsTests
{
    // Proves GB is binary (1024^3), not decimal (10^9). The thresholds came from Task Manager, which uses binary units.
    [Fact]
    public void BytesPerGb_IsBinaryGigabyte()
    {
        Assert.Equal(1_073_741_824L, ByteUnits.BytesPerGb);
    }

    // Proves the default threshold limits convert to exact byte counts, so the evaluator's
    // "at the limit" tests work against the precise values instead of rounded ones.
    [Theory]
    [InlineData(5.5, 5_905_580_032L)]
    [InlineData(12.5, 13_421_772_800L)]
    [InlineData(0.5, 536_870_912L)]
    [InlineData(0.0, 0L)]
    public void FromGb_DefaultLimits_ConvertExactly(double gb, long expectedBytes)
    {
        Assert.Equal(expectedBytes, ByteUnits.FromGb(gb));
    }

    // Proves a GB value that isn't a whole byte count rounds to the nearest byte instead of being truncated
    // or rejected. 0.1 GB is 107374182.4 bytes, so it rounds down to 107374182.
    [Fact]
    public void FromGb_FractionalByteCount_RoundsToNearestByte()
    {
        Assert.Equal(107_374_182L, ByteUnits.FromGb(0.1));
    }

    // Proves the tie rule is away from zero, not .NET's default banker's rounding. Under to-even
    // rounding, 0.5 bytes would give 0 and 2.5 bytes would give 2. The inputs are exact doubles, so each one really is a tie.
    [Theory]
    [InlineData(0.5 / 1073741824.0, 1L)]
    [InlineData(2.5 / 1073741824.0, 3L)]
    public void FromGb_HalfByteTie_RoundsAwayFromZero(double gb, long expectedBytes)
    {
        Assert.Equal(expectedBytes, ByteUnits.FromGb(gb));
    }

    // Proves invalid limits fail loudly. A negative, NaN, or infinite limit would make every
    // comparison meaningless, and a value of 2^63 bytes or more would overflow a long when cast.
    [Theory]
    [InlineData(-0.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(8_589_934_592.0)] // 2^33 GB = 2^63 bytes, the first value that doesn't fit in a long.
    [InlineData(double.MaxValue)]
    public void FromGb_InvalidInput_Throws(double gb)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ByteUnits.FromGb(gb));
    }

    // Proves ToGb divides by 1024^3. 5 GiB of bytes reads as 5.0, not the 5.37 a decimal-GB conversion would give.
    [Fact]
    public void ToGb_UsesBinaryUnits()
    {
        Assert.Equal(5.0, ByteUnits.ToGb(5_368_709_120L));
    }

    // Proves FormatGb always shows exactly three decimals. The last case is the fixture GPU's
    // 17095983104 bytes = 15.921875 GB, which rounds to 15.922.
    [Theory]
    [InlineData(0L, "0.000")]
    [InlineData(5_905_580_032L, "5.500")]
    [InlineData(5_905_580_033L, "5.500")]
    [InlineData(17_095_983_104L, "15.922")]
    public void FormatGb_ThreeDecimalsInvariant(long bytes, string expected)
    {
        Assert.Equal(expected, ByteUnits.FormatGb(bytes));
    }

    // Proves FormatGb ignores the thread culture. de-DE uses "," as its decimal separator, which would break CSV columns.
    [Fact]
    public void FormatGb_UnderGermanCulture_StillUsesDot()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");

            Assert.Equal("5.500", ByteUnits.FormatGb(5_905_580_032L));
        }
        finally
        {
            // Restore the culture so this test doesn't leak de-DE into other tests on the same thread.
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }
}