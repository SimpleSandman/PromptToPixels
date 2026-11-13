using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.Thresholds;

/// <summary>
/// Tests that HarnessReadings rejects a negative reading with ArgumentOutOfRangeException naming the property, and
/// accepts zero. Null (not measured) is covered by ThresholdEvaluatorTests, which relies on it.
/// </summary>
/// <remarks>
/// Interview angle: where input validation belongs. A negative raw reading is bad data, not a failed rule, so the record
/// rejects it when it is created, and ThresholdEvaluator only compares valid readings against limits. The evaluator still
/// computes negative differences on purpose (shared memory that shrank, an eject that ended below the baseline), which is
/// why the sign check can't simply live there. An object initializer and <c>with</c> both go through the same init
/// accessor, so one check covers both.
/// </remarks>
public class HarnessReadingsTests
{
    // Creates readings with one property set through an object initializer, in its smallest unit (1 byte or 1 tick).
    // Every other property stays null. An unknown name throws, so a typo in a test case can't pass without testing anything.
    private static HarnessReadings Initialize(string property, long value)
    {
        return property switch
        {
            nameof(HarnessReadings.DedicatedAfterFreeBytes) => new HarnessReadings { DedicatedAfterFreeBytes = value },
            nameof(HarnessReadings.DedicatedWithLlmBytes) => new HarnessReadings { DedicatedWithLlmBytes = value },
            nameof(HarnessReadings.SharedAfterFreeBytes) => new HarnessReadings { SharedAfterFreeBytes = value },
            nameof(HarnessReadings.SharedWithLlmBytes) => new HarnessReadings { SharedWithLlmBytes = value },
            nameof(HarnessReadings.DedicatedAfterEjectBytes) => new HarnessReadings { DedicatedAfterEjectBytes = value },
            nameof(HarnessReadings.LlmLoadTime) => new HarnessReadings { LlmLoadTime = TimeSpan.FromTicks(value) },
            nameof(HarnessReadings.WarmGenerationTime) => new HarnessReadings { WarmGenerationTime = TimeSpan.FromTicks(value) },
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown reading."),
        };
    }

    // Reads one property back in its smallest unit, so a test can check the value that was stored.
    private static long? Read(HarnessReadings readings, string property)
    {
        return property switch
        {
            nameof(HarnessReadings.DedicatedAfterFreeBytes) => readings.DedicatedAfterFreeBytes,
            nameof(HarnessReadings.DedicatedWithLlmBytes) => readings.DedicatedWithLlmBytes,
            nameof(HarnessReadings.SharedAfterFreeBytes) => readings.SharedAfterFreeBytes,
            nameof(HarnessReadings.SharedWithLlmBytes) => readings.SharedWithLlmBytes,
            nameof(HarnessReadings.DedicatedAfterEjectBytes) => readings.DedicatedAfterEjectBytes,
            nameof(HarnessReadings.LlmLoadTime) => readings.LlmLoadTime?.Ticks,
            nameof(HarnessReadings.WarmGenerationTime) => readings.WarmGenerationTime?.Ticks,
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown reading."),
        };
    }

    // Proves every reading rejects -1 (1 byte or 1 tick below zero) and names the property in ParamName. A negative
    // reading means the measuring code is broken, so it fails where the readings are built, not later in Evaluate.
    [Theory]
    [InlineData(nameof(HarnessReadings.DedicatedAfterFreeBytes))]
    [InlineData(nameof(HarnessReadings.DedicatedWithLlmBytes))]
    [InlineData(nameof(HarnessReadings.SharedAfterFreeBytes))]
    [InlineData(nameof(HarnessReadings.SharedWithLlmBytes))]
    [InlineData(nameof(HarnessReadings.DedicatedAfterEjectBytes))]
    [InlineData(nameof(HarnessReadings.LlmLoadTime))]
    [InlineData(nameof(HarnessReadings.WarmGenerationTime))]
    public void MinusOne_ThrowsNamingTheProperty(string property)
    {
        Assert.Throws<ArgumentOutOfRangeException>(property, () => Initialize(property, -1));
    }

    // Proves every reading accepts 0 and stores it unchanged. Zero bytes or zero time is a real value, not an error.
    [Theory]
    [InlineData(nameof(HarnessReadings.DedicatedAfterFreeBytes))]
    [InlineData(nameof(HarnessReadings.DedicatedWithLlmBytes))]
    [InlineData(nameof(HarnessReadings.SharedAfterFreeBytes))]
    [InlineData(nameof(HarnessReadings.SharedWithLlmBytes))]
    [InlineData(nameof(HarnessReadings.DedicatedAfterEjectBytes))]
    [InlineData(nameof(HarnessReadings.LlmLoadTime))]
    [InlineData(nameof(HarnessReadings.WarmGenerationTime))]
    public void Zero_IsAccepted(string property)
    {
        Assert.Equal(0L, Read(Initialize(property, 0), property));
    }

    // Proves `with` rejects a negative reading too, with the same ParamName. Tests and callers change one reading with
    // `with`, so that path must not get around the check.
    [Fact]
    public void With_MinusOne_ThrowsNamingTheProperty()
    {
        HarnessReadings valid = new() { DedicatedAfterFreeBytes = 4_294_967_296L };

        Assert.Throws<ArgumentOutOfRangeException>(
            nameof(HarnessReadings.DedicatedAfterFreeBytes),
            () => valid with { DedicatedAfterFreeBytes = -1 });
    }
}