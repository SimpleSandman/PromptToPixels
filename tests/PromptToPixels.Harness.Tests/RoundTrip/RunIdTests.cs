using PromptToPixels.Harness.RoundTrip;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RunId.FromUtc: the exact text for a fixed instant, conversion to UTC, and dropping the fraction of a second.
/// </summary>
/// <remarks>
/// Interview angle: identifiers derived from time. A run id names files, so it must be the same text for the same
/// instant on any machine and in any time zone, and it must never round up into a later second (or day) than the one
/// the run started in.
/// </remarks>
public class RunIdTests
{
    // Proves the format: yyyyMMdd, "T", HHmmss, "Z", with no separators.
    [Fact]
    public void FromUtc_FixedInstant()
    {
        Assert.Equal("20261117T153012Z", RunId.FromUtc(new DateTimeOffset(2026, 11, 17, 15, 30, 12, TimeSpan.Zero)));
    }

    // Proves a start time with an offset is converted to UTC first: 16:30:12 at +01:00 is 15:30:12Z.
    [Fact]
    public void FromUtc_WithOffset_ConvertsToUtc()
    {
        Assert.Equal("20261117T153012Z", RunId.FromUtc(new DateTimeOffset(2026, 11, 17, 16, 30, 12, TimeSpan.FromHours(1))));
    }

    // Proves the fraction is dropped, never rounded: the last tick of a day (23:59:59.9999999) stays on that day and in
    // that second.
    [Fact]
    public void FromUtc_DropsTheFraction()
    {
        DateTimeOffset lastTick = new DateTimeOffset(2026, 11, 17, 23, 59, 59, 999, TimeSpan.Zero).AddTicks(9_999);

        Assert.Equal("20261117T235959Z", RunId.FromUtc(lastTick));
    }
}
