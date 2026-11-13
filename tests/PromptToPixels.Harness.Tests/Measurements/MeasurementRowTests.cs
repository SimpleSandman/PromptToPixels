using PromptToPixels.Harness.Measurements;

using Xunit;

namespace PromptToPixels.Harness.Tests.Measurements;

/// <summary>
/// Tests that MeasurementRow rejects negative readings. A negative byte count, Elapsed, or Iteration throws
/// ArgumentOutOfRangeException naming the field, through the constructor and through <c>with</c>. Zero and null are accepted.
/// </summary>
/// <remarks>
/// Interview angle: invariants on a positional record. A record can be created two ways: the primary constructor and a
/// <c>with</c> expression. A property initializer writes the backing field directly and skips the init accessor, while
/// <c>with</c> calls the init accessor and never runs the initializer. A check in only one of those places leaves the other
/// way open, so every field is tested at -1 through both, and at 0 to show zero itself is allowed.
/// </remarks>
public class MeasurementRowTests
{
    // Valid default values, in the field's own unit. They are all positive, so only the field under test can be negative.
    private const int ValidIteration = 3;
    private const long ValidDedicatedBytes = 5_905_580_032L;
    private const long ValidSharedBytes = 536_870_912L;
    private const long ValidSystemRamBytes = 17_179_869_184L;
    private const long ValidComfyUiFreeBytes = 4_294_967_296L;
    private const long ValidElapsedTicks = 12_345_000L;

    private static readonly DateTimeOffset Timestamp = new(2026, 11, 11, 21, 55, 30, TimeSpan.Zero);

    // Builds a row through the primary constructor. Every argument defaults to a valid value, so a caller overrides only
    // the field it is testing. Elapsed is given in ticks because a TimeSpan can't be a default parameter value.
    private static MeasurementRow Construct(
        int iteration = ValidIteration,
        long dedicatedVramBytes = ValidDedicatedBytes,
        long sharedVramBytes = ValidSharedBytes,
        long systemRamBytes = ValidSystemRamBytes,
        long? comfyUiFreeVramBytes = ValidComfyUiFreeBytes,
        long elapsedTicks = ValidElapsedTicks)
    {
        return new MeasurementRow(
            RunId: "run-001",
            Iteration: iteration,
            StepName: "after_free",
            TimestampUtc: Timestamp,
            DedicatedVramBytes: dedicatedVramBytes,
            SharedVramBytes: sharedVramBytes,
            SystemRamBytes: systemRamBytes,
            ComfyUiFreeVramBytes: comfyUiFreeVramBytes,
            Elapsed: TimeSpan.FromTicks(elapsedTicks),
            Notes: "ok");
    }

    // Builds a row through the constructor with one field set to the value, in that field's smallest unit (1, 1 byte, or
    // 1 tick). An unknown name throws, so a typo in a test case can't build a valid row and pass without testing anything.
    private static MeasurementRow Construct(string field, long value)
    {
        return field switch
        {
            nameof(MeasurementRow.Iteration) => Construct(iteration: checked((int)value)),
            nameof(MeasurementRow.DedicatedVramBytes) => Construct(dedicatedVramBytes: value),
            nameof(MeasurementRow.SharedVramBytes) => Construct(sharedVramBytes: value),
            nameof(MeasurementRow.SystemRamBytes) => Construct(systemRamBytes: value),
            nameof(MeasurementRow.ComfyUiFreeVramBytes) => Construct(comfyUiFreeVramBytes: value),
            nameof(MeasurementRow.Elapsed) => Construct(elapsedTicks: value),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field."),
        };
    }

    // Copies a valid row with `with`, changing one field to the value in its smallest unit.
    private static MeasurementRow With(string field, long value)
    {
        MeasurementRow row = Construct();
        return field switch
        {
            nameof(MeasurementRow.Iteration) => row with { Iteration = checked((int)value) },
            nameof(MeasurementRow.DedicatedVramBytes) => row with { DedicatedVramBytes = value },
            nameof(MeasurementRow.SharedVramBytes) => row with { SharedVramBytes = value },
            nameof(MeasurementRow.SystemRamBytes) => row with { SystemRamBytes = value },
            nameof(MeasurementRow.ComfyUiFreeVramBytes) => row with { ComfyUiFreeVramBytes = value },
            nameof(MeasurementRow.Elapsed) => row with { Elapsed = TimeSpan.FromTicks(value) },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field."),
        };
    }

    // Reads one field back in its smallest unit, so a test can check the value that was stored.
    private static long? Read(MeasurementRow row, string field)
    {
        return field switch
        {
            nameof(MeasurementRow.Iteration) => row.Iteration,
            nameof(MeasurementRow.DedicatedVramBytes) => row.DedicatedVramBytes,
            nameof(MeasurementRow.SharedVramBytes) => row.SharedVramBytes,
            nameof(MeasurementRow.SystemRamBytes) => row.SystemRamBytes,
            nameof(MeasurementRow.ComfyUiFreeVramBytes) => row.ComfyUiFreeVramBytes,
            nameof(MeasurementRow.Elapsed) => row.Elapsed?.Ticks,
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field."),
        };
    }

    // Proves the constructor rejects -1, the negative value closest to zero, in every covered field, and names that field in
    // ParamName. A negative reading is a bug in the code that measured it, so it fails where the row is created.
    [Theory]
    [InlineData(nameof(MeasurementRow.Iteration))]
    [InlineData(nameof(MeasurementRow.DedicatedVramBytes))]
    [InlineData(nameof(MeasurementRow.SharedVramBytes))]
    [InlineData(nameof(MeasurementRow.SystemRamBytes))]
    [InlineData(nameof(MeasurementRow.ComfyUiFreeVramBytes))]
    [InlineData(nameof(MeasurementRow.Elapsed))]
    public void Constructor_MinusOne_ThrowsNamingTheField(string field)
    {
        Assert.Throws<ArgumentOutOfRangeException>(field, () => Construct(field, -1));
    }

    // Proves `with` rejects -1 in every covered field too, with the same ParamName. `with` skips the property initializers
    // the constructor path relies on, so without its own check it would let a negative value in.
    [Theory]
    [InlineData(nameof(MeasurementRow.Iteration))]
    [InlineData(nameof(MeasurementRow.DedicatedVramBytes))]
    [InlineData(nameof(MeasurementRow.SharedVramBytes))]
    [InlineData(nameof(MeasurementRow.SystemRamBytes))]
    [InlineData(nameof(MeasurementRow.ComfyUiFreeVramBytes))]
    [InlineData(nameof(MeasurementRow.Elapsed))]
    public void With_MinusOne_ThrowsNamingTheField(string field)
    {
        Assert.Throws<ArgumentOutOfRangeException>(field, () => With(field, -1));
    }

    // Proves 0 is accepted and stored unchanged in every covered field. The rule is "not negative", not "positive":
    // the first iteration can be 0, a step can show 0 bytes in use, and a step can take 0 ticks.
    [Theory]
    [InlineData(nameof(MeasurementRow.Iteration))]
    [InlineData(nameof(MeasurementRow.DedicatedVramBytes))]
    [InlineData(nameof(MeasurementRow.SharedVramBytes))]
    [InlineData(nameof(MeasurementRow.SystemRamBytes))]
    [InlineData(nameof(MeasurementRow.ComfyUiFreeVramBytes))]
    [InlineData(nameof(MeasurementRow.Elapsed))]
    public void Constructor_Zero_IsAccepted(string field)
    {
        Assert.Equal(0L, Read(Construct(field, 0), field));
    }

    // Proves the constructor still accepts null for ComfyUiFreeVramBytes and Elapsed. Null means "not measured", so the
    // negative check must apply only to values that are present.
    [Fact]
    public void Constructor_NullOptionalValues_AreAccepted()
    {
        MeasurementRow row = new(
            RunId: "run-001",
            Iteration: ValidIteration,
            StepName: "after_free",
            TimestampUtc: Timestamp,
            DedicatedVramBytes: ValidDedicatedBytes,
            SharedVramBytes: ValidSharedBytes,
            SystemRamBytes: ValidSystemRamBytes,
            ComfyUiFreeVramBytes: null,
            Elapsed: null,
            Notes: "ok");

        Assert.Null(row.ComfyUiFreeVramBytes);
        Assert.Null(row.Elapsed);
    }
}