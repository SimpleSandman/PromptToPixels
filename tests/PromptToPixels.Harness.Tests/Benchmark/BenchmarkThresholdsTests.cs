using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// Tests BenchmarkThresholds.From: the default limits for a normal run, and for a forced failure the same limits with a
/// warm-generation limit of zero.
/// </summary>
/// <remarks>
/// Interview angle: testing the test's own failure path. A benchmark that can only pass proves nothing, so the harness
/// has a switch that must make a run fail. These tests pin that switch without a GPU: it changes one limit and nothing
/// else, and with that limit the smallest possible measured time, one tick, is already a violation of the warm rule.
/// </remarks>
public class BenchmarkThresholdsTests
{
    // Proves a normal run gets the default limits.
    [Fact]
    public void From_NotForced_EqualsTheDefaults()
    {
        Assert.Equal(HarnessThresholds.Default, BenchmarkThresholds.From(forcedFailure: false));
    }

    // Proves a forced failure sets the warm-generation limit to zero and leaves the other five limits at their defaults.
    [Fact]
    public void From_Forced_ZeroWarmLimit_OtherLimitsUnchanged()
    {
        HarnessThresholds forced = BenchmarkThresholds.From(forcedFailure: true);

        Assert.Equal(TimeSpan.Zero, forced.MaxWarmGenerationTime);
        Assert.Equal(HarnessThresholds.Default.MaxDedicatedAfterFreeBytes, forced.MaxDedicatedAfterFreeBytes);
        Assert.Equal(HarnessThresholds.Default.MaxDedicatedWithLlmBytes, forced.MaxDedicatedWithLlmBytes);
        Assert.Equal(HarnessThresholds.Default.MaxSharedGrowthOnLlmLoadBytes, forced.MaxSharedGrowthOnLlmLoadBytes);
        Assert.Equal(HarnessThresholds.Default.MaxEjectAboveFreeBytes, forced.MaxEjectAboveFreeBytes);
        Assert.Equal(HarnessThresholds.Default.MaxLlmLoadTime, forced.MaxLlmLoadTime);
    }

    // Proves the forced limits really fail a run: a warm generation time of one tick, the smallest time above zero, is
    // an over-limit violation of the warm rule.
    [Fact]
    public void From_Forced_OneTickOfWarmTime_IsOverLimit()
    {
        HarnessReadings readings = new() { WarmGenerationTime = TimeSpan.FromTicks(1) };

        IReadOnlyList<ThresholdViolation> violations = ThresholdEvaluator.Evaluate(readings, BenchmarkThresholds.From(forcedFailure: true));

        ThresholdViolation warm = Assert.Single(violations, violation => violation.Rule == ThresholdRule.WarmGenerationTime);
        Assert.Equal(ViolationKind.OverLimit, warm.Kind);
    }
}
