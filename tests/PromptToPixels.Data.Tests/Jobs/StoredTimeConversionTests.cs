using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests StoredTime, the conversion between the job's times and the stored DateTime values: kind Utc, the same instant,
/// the digits below a microsecond cut and never rounded, a kind other than Utc refused, and the extreme values.
/// </summary>
/// <remarks>
/// Interview angle: owning a conversion instead of trusting the provider with it. The provider also cuts a seventh
/// digit, which Persistence/StoredTimeTests shows, but the cut here makes the value a row will hold known before the
/// save, so a time read back can be compared exactly. These tests run with no database. Every expected tick count is
/// FixedTime.Value plus a tick count written as a literal.
/// </remarks>
public class StoredTimeConversionTests
{
    // FixedTime.Value, 2026-01-02 03:04:05 UTC, written at +02:00.
    private static readonly DateTimeOffset PlusTwo = new(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2));

    // Proves a time given at another offset comes back as a DateTime of kind Utc.
    [Fact]
    public void ToStored_AnyTime_HasKindUtc()
    {
        DateTime stored = StoredTime.ToStored(PlusTwo);

        Assert.Equal(DateTimeKind.Utc, stored.Kind);
    }

    // Proves a time at +02:00 gives the same instant: the ticks of FixedTime.Value in UTC.
    [Fact]
    public void ToStored_TimeAtPlusTwo_GivesSameInstant()
    {
        DateTime stored = StoredTime.ToStored(PlusTwo);

        Assert.Equal(FixedTime.Value.UtcTicks, stored.Ticks);
    }

    // Proves the digit below a microsecond is cut and never rounded up: ticks that end in 1, 5, or 9 all give 1,234,560
    // ticks after the base.
    [Theory]
    [InlineData(1_234_561L)]
    [InlineData(1_234_565L)]
    [InlineData(1_234_569L)]
    public void ToStored_TicksBelowMicrosecond_AreCutNotRounded(long givenTicks)
    {
        DateTime stored = StoredTime.ToStored(FixedTime.Value.AddTicks(givenTicks));

        Assert.Equal(FixedTime.Value.AddTicks(1_234_560).UtcTicks, stored.Ticks);
    }

    // Proves a time in whole microseconds keeps its ticks.
    [Fact]
    public void ToStored_WholeMicroseconds_KeepsTicks()
    {
        DateTime stored = StoredTime.ToStored(FixedTime.Value.AddTicks(1_234_560));

        Assert.Equal(FixedTime.Value.AddTicks(1_234_560).UtcTicks, stored.Ticks);
    }

    // Proves a stored DateTime of kind Utc comes back at offset zero with the same ticks.
    [Fact]
    public void FromStored_UtcTime_GivesOffsetZeroWithSameTicks()
    {
        DateTime stored = FixedTime.Value.AddTicks(1_234_560).UtcDateTime;

        DateTimeOffset time = StoredTime.FromStored(stored);

        Assert.Equal(TimeSpan.Zero, time.Offset);
        Assert.Equal(stored.Ticks, time.Ticks);
    }

    // Proves a DateTime whose kind is Local or Unspecified is refused with InvalidOperationException, so a time that was
    // never stored as Utc cannot pass as a stored time.
    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void FromStored_KindNotUtc_ThrowsInvalidOperation(DateTimeKind kind)
    {
        DateTime stored = DateTime.SpecifyKind(FixedTime.Value.UtcDateTime, kind);

        Assert.Throws<InvalidOperationException>(() => StoredTime.FromStored(stored));
    }

    // Proves the smallest and the largest DateTimeOffset convert to stored form and back with no exception, at offset
    // zero. No database is involved.
    [Theory]
    [InlineData("MinValue")]
    [InlineData("MaxValue")]
    public void BothDirections_SmallestAndLargestValue_ConvertWithoutException(string which)
    {
        DateTimeOffset value = which switch
        {
            "MinValue" => DateTimeOffset.MinValue,
            "MaxValue" => DateTimeOffset.MaxValue,
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, "Unknown value."),
        };

        DateTimeOffset back = StoredTime.FromStored(StoredTime.ToStored(value));

        Assert.Equal(TimeSpan.Zero, back.Offset);
    }

    // Proves a time in whole microseconds survives both directions unchanged: same ticks, offset zero.
    [Fact]
    public void BothDirections_WholeMicroseconds_ComeBackUnchanged()
    {
        DateTimeOffset time = FixedTime.Value.AddTicks(1_234_560);

        DateTimeOffset back = StoredTime.FromStored(StoredTime.ToStored(time));

        Assert.Equal(time.UtcTicks, back.UtcTicks);
        Assert.Equal(TimeSpan.Zero, back.Offset);
    }
}
