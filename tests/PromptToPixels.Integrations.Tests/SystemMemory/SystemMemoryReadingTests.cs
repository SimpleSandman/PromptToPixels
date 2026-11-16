using System.Reflection;

using PromptToPixels.Integrations.SystemMemory;

using Xunit;

namespace PromptToPixels.Integrations.Tests.SystemMemory;

/// <summary>
/// Tests SystemMemoryReading: "used" as total minus available, the constructor's three rules, value equality, and that
/// no property can be set after construction.
/// </summary>
/// <remarks>
/// Interview angle: making invalid states unrepresentable. Every rule is checked once, in the constructor, and the
/// properties are get-only, so neither a caller nor a <c>with</c> expression can build a reading with no RAM or with
/// more free memory than total. The tests cover both sides of each boundary with the values captured on the developer's
/// machine, and a reflection check pins the "no setter" design so a later switch to a positional record would fail.
/// </remarks>
public class SystemMemoryReadingTests
{
    // Captured on the developer's machine with GlobalMemoryStatusEx: total and available physical memory in bytes.
    private const long CapturedTotal = 33_993_306_112L;
    private const long CapturedAvailable = 17_804_697_600L;

    // Proves the captured values give "used" as total minus available (16188608512 bytes) and keep both inputs as given.
    [Fact]
    public void Constructor_CapturedValues_UsedIsTotalMinusAvailable()
    {
        SystemMemoryReading reading = new(CapturedTotal, CapturedAvailable);

        Assert.Equal(33_993_306_112L, reading.TotalBytes);
        Assert.Equal(17_804_697_600L, reading.AvailableBytes);
        Assert.Equal(16_188_608_512L, reading.UsedBytes);
    }

    // Proves available equal to total is allowed (the upper boundary) and gives used 0.
    [Fact]
    public void UsedBytes_AvailableEqualsTotal_IsZero()
    {
        Assert.Equal(0L, new SystemMemoryReading(CapturedTotal, CapturedTotal).UsedBytes);
    }

    // Proves available 0 is allowed (the lower boundary) and gives used equal to total.
    [Fact]
    public void UsedBytes_AvailableZero_EqualsTotal()
    {
        Assert.Equal(CapturedTotal, new SystemMemoryReading(CapturedTotal, 0L).UsedBytes);
    }

    // Proves a total of 0 or less is rejected, naming totalBytes: a machine with no RAM means the read is broken.
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void Constructor_TotalNotPositive_ThrowsNamingTotalBytes(long totalBytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>("totalBytes", () => new SystemMemoryReading(totalBytes, 0L));
    }

    // Proves negative available memory is rejected, naming availableBytes.
    [Fact]
    public void Constructor_NegativeAvailable_ThrowsNamingAvailableBytes()
    {
        Assert.Throws<ArgumentOutOfRangeException>("availableBytes", () => new SystemMemoryReading(CapturedTotal, -1L));
    }

    // Proves available memory one byte above total is rejected, naming availableBytes, so "used" can never be negative.
    [Fact]
    public void Constructor_AvailableOneByteAboveTotal_ThrowsNamingAvailableBytes()
    {
        Assert.Throws<ArgumentOutOfRangeException>("availableBytes", () => new SystemMemoryReading(CapturedTotal, CapturedTotal + 1));
    }

    // Proves two readings with the same numbers are equal and hash alike, so readings compare by value like the
    // other records in this code base.
    [Fact]
    public void Equality_SameNumbers_AreEqual()
    {
        SystemMemoryReading first = new(CapturedTotal, CapturedAvailable);
        SystemMemoryReading second = new(CapturedTotal, CapturedAvailable);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    // Proves none of the three properties has a set or init accessor. A with expression can only change properties
    // that have one, so this is what keeps "with" from producing a reading that skipped the constructor's rules.
    [Fact]
    public void Properties_HaveNoSetters()
    {
        string[] propertyNames =
        [
            nameof(SystemMemoryReading.TotalBytes),
            nameof(SystemMemoryReading.AvailableBytes),
            nameof(SystemMemoryReading.UsedBytes),
        ];

        foreach (string propertyName in propertyNames)
        {
            PropertyInfo? property = typeof(SystemMemoryReading).GetProperty(propertyName);

            Assert.NotNull(property);
            Assert.Null(property.SetMethod);
        }
    }
}
