using PromptToPixels.Integrations.Gpu;

using Xunit;

namespace PromptToPixels.Integrations.Tests.Gpu;

/// <summary>
/// Tests parsing of Windows "GPU Adapter Memory" counter instance names and per-LUID summing,
/// using real names captured from the developer's machine.
/// </summary>
/// <remarks>
/// Interview angle: strict parsing of external identifiers. The tests show the parser accepts the exact
/// format Windows emits, including lowercase hex, and rejects lookalikes. That includes GPU Engine names,
/// a trailing newline that a <c>$</c> anchor would allow, non-ASCII digits that <c>\d</c> would allow, and a phys index too
/// big for an int, which must come back as a FormatException, never an OverflowException. The LUIDs in these tests are
/// test data only; src never hard-codes one, because a LUID changes across reboots.
/// </remarks>
public class GpuCounterInstanceNameTests
{
    // Real instance names and "Dedicated Usage" values from the developer's machine.
    private const string RealDiscreteGpu = "luid_0x00000000_0x00017eb1_phys_0";
    private const long RealDiscreteGpuBytes = 2_641_379_328L;
    private const string RealSecondAdapter = "luid_0x00000000_0x0001a151_phys_0";
    private const long RealSecondAdapterBytes = 0L;

    // Proves both real names parse into the right LUID and phys index. Windows writes the hex in lowercase.
    [Theory]
    [InlineData(RealDiscreteGpu, 0x00000000u, 0x00017eb1u, 0)]
    [InlineData(RealSecondAdapter, 0x00000000u, 0x0001a151u, 0)]
    public void Parse_RealInstanceNames(string instanceName, uint expectedHigh, uint expectedLow, int expectedPhys)
    {
        GpuCounterInstanceName parsed = GpuCounterInstanceName.Parse(instanceName);

        Assert.Equal(new GpuLuid(expectedHigh, expectedLow), parsed.Luid);
        Assert.Equal(expectedPhys, parsed.Phys);
    }

    // Proves uppercase hex parses to the same LUID value. Hex case isn't significant, even though Windows emits lowercase.
    [Fact]
    public void Parse_UppercaseHex_ParsesSameValue()
    {
        GpuCounterInstanceName parsed = GpuCounterInstanceName.Parse("luid_0x00000000_0x0001784C_phys_0");

        Assert.Equal(new GpuLuid(0x00000000u, 0x0001784cu), parsed.Luid);
    }

    // Proves GpuLuid.ToString writes lowercase, zero-padded hex like Windows, so a parsed LUID formats back
    // to the text found in the counter name.
    [Theory]
    [InlineData(RealDiscreteGpu, "0x00000000_0x00017eb1")]
    [InlineData("luid_0x00000000_0x0001784C_phys_0", "0x00000000_0x0001784c")]
    public void Luid_ToString_IsLowercaseWindowsFormat(string instanceName, string expected)
    {
        Assert.Equal(expected, GpuCounterInstanceName.Parse(instanceName).Luid.ToString());
    }

    // Proves a non-zero high group is read into High, not dropped or swapped with Low, and is formatted back in full.
    // Every real name above has a zero high group, so a bug that ignored or swapped it would pass all of them. This
    // synthetic name has different values in the two groups, and its high group uses all 32 bits (the top bit is set).
    [Fact]
    public void Parse_NonZeroHighGroup_KeepsAllBitsAndFormatsBack()
    {
        GpuLuid luid = GpuCounterInstanceName.Parse("luid_0x8000abcd_0x00017eb1_phys_0").Luid;

        Assert.Equal(new GpuLuid(0x8000abcdu, 0x00017eb1u), luid);
        Assert.Equal("0x8000abcd_0x00017eb1", luid.ToString());
    }

    // Proves a multi-digit phys index parses. The format puts no limit on the number of digits.
    [Fact]
    public void Parse_MultiDigitPhys()
    {
        Assert.Equal(12, GpuCounterInstanceName.Parse("luid_0x00000000_0x00017eb1_phys_12").Phys);
    }

    // Proves malformed names are rejected by both entry points: TryParse returns false and Parse throws
    // FormatException. Each case is a plausible near-miss that a loose pattern would accept.
    [Theory]
    [InlineData("")]
    [InlineData("0x00000000_0x00017eb1_phys_0")] // Missing the luid_ prefix.
    [InlineData("luid_0x0000000_0x00017eb1_phys_0")] // Only 7 hex digits in the high group.
    [InlineData("luid_0x00000000_0x00017eg1_phys_0")] // 'g' is not hex.
    [InlineData("luid_0x00000000_0x00017eb1")] // Missing _phys_.
    [InlineData("luid_0x00000000_0x00017eb1_phys_")] // Empty phys index.
    [InlineData("luid_0x00000000_0x00017eb1_phys_-1")] // Negative phys index.
    [InlineData("luid_0x00000000_0x00017eb1_phys_0_extra")] // Trailing junk.
    [InlineData("pid_1234_luid_0x00000000_0x00017eb1_phys_0_eng_0_engtype_3D")] // GPU Engine counter name.
    [InlineData("luid_0x00000000_0x00017eb1_phys_0\n")] // Trailing newline, which a $ anchor would accept.
    [InlineData(" luid_0x00000000_0x00017eb1_phys_0")] // Leading space.
    [InlineData("luid_0x00000000_0x00017eb1_phys_٣")] // Arabic-Indic digit three, which \d would accept.
    public void MalformedName_TryParseFalse_ParseThrowsFormatException(string instanceName)
    {
        Assert.False(GpuCounterInstanceName.TryParse(instanceName, out _));
        Assert.Throws<FormatException>(() => GpuCounterInstanceName.Parse(instanceName));
    }

    // Proves a phys index too large for an int is a format error, not a crash. TryParse returns false and Parse
    // throws FormatException, never OverflowException, so callers only have to catch one exception type.
    [Theory]
    [InlineData("luid_0x00000000_0x00017eb1_phys_2147483648")] // int.MaxValue + 1.
    [InlineData("luid_0x00000000_0x00017eb1_phys_99999999999999999999")]
    public void OversizedPhys_TryParseFalse_ParseThrowsFormatException(string instanceName)
    {
        Assert.False(GpuCounterInstanceName.TryParse(instanceName, out _));
        FormatException ex = Assert.Throws<FormatException>(() => GpuCounterInstanceName.Parse(instanceName));
        Assert.IsNotType<OverflowException>(ex);
    }

    // Proves int.MaxValue itself is still a valid phys index, so the overflow check sits exactly at the int boundary.
    [Fact]
    public void Parse_PhysAtIntMaxValue_Succeeds()
    {
        Assert.Equal(int.MaxValue, GpuCounterInstanceName.Parse("luid_0x00000000_0x00017eb1_phys_2147483647").Phys);
    }

    // Proves TryParse handles null by returning false instead of throwing, and Parse rejects null with ArgumentNullException.
    [Fact]
    public void Null_TryParseFalse_ParseThrowsArgumentNull()
    {
        Assert.False(GpuCounterInstanceName.TryParse(null, out _));
        Assert.Throws<ArgumentNullException>(() => GpuCounterInstanceName.Parse(null!));
    }

    // Proves summing the real counter output keeps the two adapters separate with their own totals,
    // including the adapter reading 0 bytes.
    [Fact]
    public void SumByLuid_RealReadings_KeepsAdaptersSeparate()
    {
        IReadOnlyDictionary<GpuLuid, long> totals = GpuCounterInstanceName.SumByLuid(
        [
            new(RealDiscreteGpu, RealDiscreteGpuBytes),
            new(RealSecondAdapter, RealSecondAdapterBytes),
        ]);

        Assert.Equal(2, totals.Count);
        Assert.Equal(RealDiscreteGpuBytes, totals[new GpuLuid(0x00000000u, 0x00017eb1u)]);
        Assert.Equal(RealSecondAdapterBytes, totals[new GpuLuid(0x00000000u, 0x0001a151u)]);
    }

    // Proves phys instances of the same LUID are added together. A synthetic phys_1 reading of 1000 bytes on the
    // discrete GPU's LUID is added to its phys_0 total, and the other adapter is unaffected.
    [Fact]
    public void SumByLuid_MultiplePhysPerLuid_AddsThem()
    {
        IReadOnlyDictionary<GpuLuid, long> totals = GpuCounterInstanceName.SumByLuid(
        [
            new(RealDiscreteGpu, RealDiscreteGpuBytes),
            new(RealSecondAdapter, RealSecondAdapterBytes),
            new("luid_0x00000000_0x00017eb1_phys_1", 1_000L),
        ]);

        Assert.Equal(2, totals.Count);
        Assert.Equal(RealDiscreteGpuBytes + 1_000L, totals[new GpuLuid(0x00000000u, 0x00017eb1u)]);
        Assert.Equal(RealSecondAdapterBytes, totals[new GpuLuid(0x00000000u, 0x0001a151u)]);
    }

    // Proves a malformed name in the readings makes the sum throw instead of silently dropping the reading,
    // which would under-report VRAM and could make a failing run look like it passed.
    [Fact]
    public void SumByLuid_MalformedName_Throws()
    {
        Assert.Throws<FormatException>(() => GpuCounterInstanceName.SumByLuid(
        [
            new(RealDiscreteGpu, RealDiscreteGpuBytes),
            new("not_a_counter_name", 123L),
        ]));
    }
}