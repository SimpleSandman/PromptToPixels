using PromptToPixels.Harness.Thresholds;
using PromptToPixels.Integrations.Units;

using Xunit;

namespace PromptToPixels.Harness.Tests.Thresholds;

/// <summary>
/// Tests ThresholdEvaluator against the spec's six rules: each one at its limit, one unit under,
/// and one unit over, plus missing data, baseline-relative rules, and reporting every failure.
/// </summary>
/// <remarks>
/// Interview angle: boundary-value testing. "Inclusive" is only proven by testing exactly at the limit
/// plus or minus the smallest unit. Storing bytes and TimeSpan ticks makes that smallest unit 1 byte or 1 tick,
/// so the boundary tests are exact instead of depending on an epsilon. The expected limits are written
/// here as literals from the spec, not read from HarnessThresholds, so a wrong default can't pass by checking itself.
/// </remarks>
public class ThresholdEvaluatorTests
{
    private const long Gb = ByteUnits.BytesPerGb;

    // Spec limits in bytes (binary GB): 5.5 GB, 12.5 GB, and 0.5 GB.
    private const long DedicatedAfterFreeLimit = 5_905_580_032L;
    private const long DedicatedWithLlmLimit = 13_421_772_800L;
    private const long HalfGb = 536_870_912L;

    private static readonly TimeSpan LlmLoadLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan WarmGenerationLimit = TimeSpan.FromSeconds(22);

    // A run where every rule passes with room to spare. Each test changes only the reading it's about,
    // so any violation it sees comes from that reading.
    private static readonly HarnessReadings AllGood = new()
    {
        DedicatedAfterFreeBytes = 4 * Gb,
        DedicatedWithLlmBytes = 10 * Gb,
        SharedAfterFreeBytes = 1 * Gb,
        SharedWithLlmBytes = (1 * Gb) + (Gb / 4),
        DedicatedAfterEjectBytes = (4 * Gb) + (Gb / 4),
        LlmLoadTime = TimeSpan.FromSeconds(5),
        WarmGenerationTime = TimeSpan.FromSeconds(15),
    };

    private static IReadOnlyList<ThresholdViolation> Evaluate(HarnessReadings readings)
    {
        return ThresholdEvaluator.Evaluate(readings, HarnessThresholds.Default);
    }

    // At or under the limit: no violations at all. One unit over: exactly one OverLimit violation, for the expected rule.
    private static void AssertBoundary(HarnessReadings readings, ThresholdRule rule, bool expectViolation)
    {
        IReadOnlyList<ThresholdViolation> violations = Evaluate(readings);

        if (expectViolation)
        {
            ThresholdViolation violation = Assert.Single(violations);
            Assert.Equal(rule, violation.Rule);
            Assert.Equal(ViolationKind.OverLimit, violation.Kind);
        }
        else
        {
            Assert.Empty(violations);
        }
    }

    // Proves the defaults match the spec exactly. The memory limits are exact byte counts, so the boundary tests below are meaningful.
    [Fact]
    public void Default_MatchesSpecLimits()
    {
        HarnessThresholds defaults = HarnessThresholds.Default;

        Assert.Equal(DedicatedAfterFreeLimit, defaults.MaxDedicatedAfterFreeBytes);
        Assert.Equal(DedicatedWithLlmLimit, defaults.MaxDedicatedWithLlmBytes);
        Assert.Equal(HalfGb, defaults.MaxSharedGrowthOnLlmLoadBytes);
        Assert.Equal(HalfGb, defaults.MaxEjectAboveFreeBytes);
        Assert.Equal(LlmLoadLimit, defaults.MaxLlmLoadTime);
        Assert.Equal(WarmGenerationLimit, defaults.MaxWarmGenerationTime);
    }

    // Proves a run with every reading inside its limit passes. An empty list is the pass signal.
    [Fact]
    public void AllReadingsWithinLimits_ReturnsNoViolations()
    {
        Assert.Empty(Evaluate(AllGood));
    }

    // Proves "dedicated VRAM after /free <= 5.5 GB" is inclusive: 1 byte under and exactly at the limit pass, 1 byte over fails.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void DedicatedAfterFree_Boundary(long offsetBytes, bool expectViolation)
    {
        HarnessReadings readings = AllGood with { DedicatedAfterFreeBytes = DedicatedAfterFreeLimit + offsetBytes };

        AssertBoundary(readings, ThresholdRule.DedicatedAfterFree, expectViolation);
    }

    // Proves "dedicated VRAM with the LLM loaded <= 12.5 GB" is inclusive, to the byte.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void DedicatedWithLlm_Boundary(long offsetBytes, bool expectViolation)
    {
        HarnessReadings readings = AllGood with { DedicatedWithLlmBytes = DedicatedWithLlmLimit + offsetBytes };

        AssertBoundary(readings, ThresholdRule.DedicatedWithLlm, expectViolation);
    }

    // Proves "shared memory growth on LLM load <= 0.5 GB" is inclusive and measured from the post-/free shared
    // reading, not from zero.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void SharedGrowthOnLlmLoad_Boundary(long offsetBytes, bool expectViolation)
    {
        HarnessReadings readings = AllGood with
        {
            SharedAfterFreeBytes = 1 * Gb,
            SharedWithLlmBytes = (1 * Gb) + HalfGb + offsetBytes,
        };

        AssertBoundary(readings, ThresholdRule.SharedGrowthOnLlmLoad, expectViolation);
    }

    // Proves "VRAM after eject within 0.5 GB above the post-/free reading" is inclusive, relative to that baseline.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void EjectAboveFree_Boundary(long offsetBytes, bool expectViolation)
    {
        HarnessReadings readings = AllGood with
        {
            DedicatedAfterFreeBytes = 4 * Gb,
            DedicatedAfterEjectBytes = (4 * Gb) + HalfGb + offsetBytes,
        };

        AssertBoundary(readings, ThresholdRule.EjectAboveFree, expectViolation);
    }

    // Proves "LLM load time <= 8 s" is inclusive down to a single tick (100 ns), the smallest TimeSpan step.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void LlmLoadTime_Boundary(long offsetTicks, bool expectViolation)
    {
        HarnessReadings readings = AllGood with { LlmLoadTime = LlmLoadLimit + TimeSpan.FromTicks(offsetTicks) };

        AssertBoundary(readings, ThresholdRule.LlmLoadTime, expectViolation);
    }

    // Proves "warm generation time <= 22 s" is inclusive down to a single tick.
    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void WarmGenerationTime_Boundary(long offsetTicks, bool expectViolation)
    {
        HarnessReadings readings = AllGood with { WarmGenerationTime = WarmGenerationLimit + TimeSpan.FromTicks(offsetTicks) };

        AssertBoundary(readings, ThresholdRule.WarmGenerationTime, expectViolation);
    }

    // Proves shared memory shrinking on LLM load (negative growth) passes instead of being treated as a large unsigned value.
    [Fact]
    public void SharedMemoryShrinksOnLlmLoad_Passes()
    {
        HarnessReadings readings = AllGood with { SharedAfterFreeBytes = 1 * Gb, SharedWithLlmBytes = Gb / 2 };

        Assert.Empty(Evaluate(readings));
    }

    // Proves the eject rule is one-sided, as the user decided. Ending 2 GB below the baseline, more than 0.5 GB away
    // in absolute terms, still passes, because only memory that wasn't released counts.
    [Fact]
    public void EjectFarBelowBaseline_Passes()
    {
        HarnessReadings readings = AllGood with { DedicatedAfterFreeBytes = 4 * Gb, DedicatedAfterEjectBytes = 2 * Gb };

        Assert.Empty(Evaluate(readings));
    }

    // Proves each missing input gives a NotMeasured violation for every rule that needs it, and for no other rule.
    // The post-/free dedicated reading feeds two rules (its own limit and the eject baseline), so both report it.
    [Theory]
    [InlineData(nameof(HarnessReadings.DedicatedAfterFreeBytes), new[] { ThresholdRule.DedicatedAfterFree, ThresholdRule.EjectAboveFree })]
    [InlineData(nameof(HarnessReadings.DedicatedWithLlmBytes), new[] { ThresholdRule.DedicatedWithLlm })]
    [InlineData(nameof(HarnessReadings.SharedAfterFreeBytes), new[] { ThresholdRule.SharedGrowthOnLlmLoad })]
    [InlineData(nameof(HarnessReadings.SharedWithLlmBytes), new[] { ThresholdRule.SharedGrowthOnLlmLoad })]
    [InlineData(nameof(HarnessReadings.DedicatedAfterEjectBytes), new[] { ThresholdRule.EjectAboveFree })]
    [InlineData(nameof(HarnessReadings.LlmLoadTime), new[] { ThresholdRule.LlmLoadTime })]
    [InlineData(nameof(HarnessReadings.WarmGenerationTime), new[] { ThresholdRule.WarmGenerationTime })]
    public void MissingReading_ReportsNotMeasured(string missingProperty, ThresholdRule[] expectedRules)
    {
        HarnessReadings readings = missingProperty switch
        {
            nameof(HarnessReadings.DedicatedAfterFreeBytes) => AllGood with { DedicatedAfterFreeBytes = null },
            nameof(HarnessReadings.DedicatedWithLlmBytes) => AllGood with { DedicatedWithLlmBytes = null },
            nameof(HarnessReadings.SharedAfterFreeBytes) => AllGood with { SharedAfterFreeBytes = null },
            nameof(HarnessReadings.SharedWithLlmBytes) => AllGood with { SharedWithLlmBytes = null },
            nameof(HarnessReadings.DedicatedAfterEjectBytes) => AllGood with { DedicatedAfterEjectBytes = null },
            nameof(HarnessReadings.LlmLoadTime) => AllGood with { LlmLoadTime = null },
            nameof(HarnessReadings.WarmGenerationTime) => AllGood with { WarmGenerationTime = null },
            _ => throw new ArgumentOutOfRangeException(nameof(missingProperty), missingProperty, "Unknown reading."),
        };

        IReadOnlyList<ThresholdViolation> violations = Evaluate(readings);

        Assert.Equal(expectedRules, violations.Select(v => v.Rule));
        Assert.All(violations, v => Assert.Equal(ViolationKind.NotMeasured, v.Kind));
    }

    // Proves an empty run (nothing measured) fails every rule exactly once. A crashed run can't pass by default.
    [Fact]
    public void NothingMeasured_EveryRuleNotMeasured()
    {
        IReadOnlyList<ThresholdViolation> violations = Evaluate(new HarnessReadings());

        Assert.Equal(Enum.GetValues<ThresholdRule>(), violations.Select(v => v.Rule));
        Assert.All(violations, v => Assert.Equal(ViolationKind.NotMeasured, v.Kind));
    }

    // Proves every failing rule is reported in one pass, in rule order, not only the first.
    // A run that is 1 unit over on everything gets six OverLimit violations.
    [Fact]
    public void EveryRuleOverByOne_ReportsAllInRuleOrder()
    {
        HarnessReadings readings = new()
        {
            DedicatedAfterFreeBytes = DedicatedAfterFreeLimit + 1,
            DedicatedWithLlmBytes = DedicatedWithLlmLimit + 1,
            SharedAfterFreeBytes = 1 * Gb,
            SharedWithLlmBytes = (1 * Gb) + HalfGb + 1,
            DedicatedAfterEjectBytes = DedicatedAfterFreeLimit + 1 + HalfGb + 1,
            LlmLoadTime = LlmLoadLimit + TimeSpan.FromTicks(1),
            WarmGenerationTime = WarmGenerationLimit + TimeSpan.FromTicks(1),
        };

        IReadOnlyList<ThresholdViolation> violations = Evaluate(readings);

        Assert.Equal(Enum.GetValues<ThresholdRule>(), violations.Select(v => v.Rule));
        Assert.All(violations, v => Assert.Equal(ViolationKind.OverLimit, v.Kind));
    }

    // Proves the message for a 1-byte overage is still readable. Both values round to "5.500 GB", so the exact byte counts are what show the difference.
    [Fact]
    public void OverLimitMemoryMessage_ShowsGbAndExactBytes()
    {
        HarnessReadings readings = AllGood with { DedicatedAfterFreeBytes = DedicatedAfterFreeLimit + 1 };

        ThresholdViolation violation = Assert.Single(Evaluate(readings));

        Assert.Equal(
            "Dedicated VRAM after /free 5.500 GB (5905580033 bytes) exceeds the limit of 5.500 GB (5905580032 bytes).",
            violation.Message);
    }

    // Proves the time message works the same way: seconds for people, ticks for the exact amount.
    [Fact]
    public void OverLimitTimeMessage_ShowsSecondsAndExactTicks()
    {
        HarnessReadings readings = AllGood with { LlmLoadTime = LlmLoadLimit + TimeSpan.FromTicks(1) };

        ThresholdViolation violation = Assert.Single(Evaluate(readings));

        Assert.Equal(
            "LLM load time 8.000 s (80000001 ticks) exceeds the limit of 8.000 s (80000000 ticks).",
            violation.Message);
    }

    // Proves the NotMeasured message names the missing reading, so the log says what to investigate.
    [Fact]
    public void NotMeasuredMessage_NamesTheReading()
    {
        ThresholdViolation violation = Assert.Single(Evaluate(AllGood with { LlmLoadTime = null }));

        Assert.Equal("LLM load time: not measured.", violation.Message);
    }

    // Proves the evaluator uses the thresholds it is given, not hard-coded defaults. A tighter 5 s limit fails a 6 s load.
    [Fact]
    public void CustomThresholds_AreRespected()
    {
        HarnessThresholds strict = HarnessThresholds.Default with { MaxLlmLoadTime = TimeSpan.FromSeconds(5) };
        HarnessReadings readings = AllGood with { LlmLoadTime = TimeSpan.FromSeconds(6) };

        ThresholdViolation violation = Assert.Single(ThresholdEvaluator.Evaluate(readings, strict));

        Assert.Equal(ThresholdRule.LlmLoadTime, violation.Rule);
    }

    // Proves null readings are an ArgumentNullException naming "readings". This is not the same as an empty run:
    // new HarnessReadings() is a real run with nothing measured and gets NotMeasured violations, while null is a caller bug.
    [Fact]
    public void NullReadings_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>("readings", () => ThresholdEvaluator.Evaluate(null!, HarnessThresholds.Default));
    }

    // Proves null thresholds are an ArgumentNullException naming "thresholds", rather than falling back to the defaults.
    [Fact]
    public void NullThresholds_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>("thresholds", () => ThresholdEvaluator.Evaluate(AllGood, null!));
    }
}