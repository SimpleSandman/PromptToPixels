using System.Globalization;

using PromptToPixels.Integrations.Units;

namespace PromptToPixels.Harness.Thresholds;

/// <summary>
/// Checks one run's readings against the thresholds and lists every rule that failed.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>An empty list means the run passed. Every rule is checked, so one run reports all its problems, not only the first.</item>
/// <item>Limits are inclusive (<c>&lt;=</c>). Memory is compared in whole bytes and time in ticks, so the
/// comparison at the limit is exact with no floating-point tolerance.</item>
/// <item>A missing input gives a <see cref="ViolationKind.NotMeasured"/> violation, so a broken run can't pass by accident.</item>
/// </list>
/// </remarks>
public static class ThresholdEvaluator
{
    /// <summary>Evaluates every rule and returns the violations in <see cref="ThresholdRule"/> order.</summary>
    public static IReadOnlyList<ThresholdViolation> Evaluate(HarnessReadings readings, HarnessThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(thresholds);

        List<ThresholdViolation> violations = [];

        CheckBytes(
            violations,
            ThresholdRule.DedicatedAfterFree,
            "Dedicated VRAM after /free",
            readings.DedicatedAfterFreeBytes,
            thresholds.MaxDedicatedAfterFreeBytes);

        CheckBytes(
            violations,
            ThresholdRule.DedicatedWithLlm,
            "Dedicated VRAM with the LLM loaded",
            readings.DedicatedWithLlmBytes,
            thresholds.MaxDedicatedWithLlmBytes);

        // Growth can be negative (shared memory shrank). That is below any non-negative limit, so it passes.
        CheckBytes(
            violations,
            ThresholdRule.SharedGrowthOnLlmLoad,
            "Shared memory growth on LLM load",
            Difference(readings.SharedWithLlmBytes, readings.SharedAfterFreeBytes),
            thresholds.MaxSharedGrowthOnLlmLoadBytes);

        // One-sided by design: only memory still held above the baseline counts. Ending lower passes.
        CheckBytes(
            violations,
            ThresholdRule.EjectAboveFree,
            "Dedicated VRAM after eject above the post-/free reading",
            Difference(readings.DedicatedAfterEjectBytes, readings.DedicatedAfterFreeBytes),
            thresholds.MaxEjectAboveFreeBytes);

        CheckTime(
            violations,
            ThresholdRule.LlmLoadTime,
            "LLM load time",
            readings.LlmLoadTime,
            thresholds.MaxLlmLoadTime);

        CheckTime(
            violations,
            ThresholdRule.WarmGenerationTime,
            "Warm generation time",
            readings.WarmGenerationTime,
            thresholds.MaxWarmGenerationTime);

        return violations;
    }

    // after − before, or null if either reading is missing. A rule built on a difference then reports NotMeasured
    // instead of comparing against a fake zero.
    private static long? Difference(long? after, long? before)
    {
        return after is long a && before is long b ? a - b : null;
    }

    // Adds a violation if a byte reading is missing or over its inclusive limit.
    private static void CheckBytes(List<ThresholdViolation> violations, ThresholdRule rule, string label, long? actual, long limit)
    {
        if (actual is not long value)
        {
            violations.Add(NotMeasured(rule, label));
            return;
        }

        if (value > limit)
        {
            // Invariant formatting, so log messages don't change with the machine's locale.
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"{label} {ByteUnits.FormatGb(value)} GB ({value} bytes) exceeds the limit of {ByteUnits.FormatGb(limit)} GB ({limit} bytes).");
            violations.Add(new ThresholdViolation(rule, ViolationKind.OverLimit, message));
        }
    }

    // Adds a violation if a time reading is missing or over its inclusive limit.
    private static void CheckTime(List<ThresholdViolation> violations, ThresholdRule rule, string label, TimeSpan? actual, TimeSpan limit)
    {
        if (actual is not TimeSpan value)
        {
            violations.Add(NotMeasured(rule, label));
            return;
        }

        if (value > limit)
        {
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"{label} {value.TotalSeconds:0.000} s ({value.Ticks} ticks) exceeds the limit of {limit.TotalSeconds:0.000} s ({limit.Ticks} ticks).");
            violations.Add(new ThresholdViolation(rule, ViolationKind.OverLimit, message));
        }
    }

    private static ThresholdViolation NotMeasured(ThresholdRule rule, string label)
    {
        return new ThresholdViolation(rule, ViolationKind.NotMeasured, $"{label}: not measured.");
    }
}