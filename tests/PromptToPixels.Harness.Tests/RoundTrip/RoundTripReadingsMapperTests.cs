using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RoundTripReadingsMapper.Map: which step and field feeds each reading, what a missing row or elapsed time gives,
/// how ambiguous input is refused, how step names are matched, and that its output works with ThresholdEvaluator.
/// </summary>
/// <remarks>
/// Interview angle: mapping bugs hide behind plausible numbers. If the mapper took shared memory where it should take
/// dedicated memory, every reading would still be a believable byte count. So every field of every row in the sample run
/// has its own value, and an expected result built from those values catches any swap. The input checks follow the same
/// idea: two rows for one step, or rows from two runs, are refused instead of letting the mapper quietly pick one.
/// </remarks>
public class RoundTripReadingsMapperTests
{
    private const string Run = "20261117T153012Z";
    private const int Iteration = 1;

    private static readonly DateTimeOffset Timestamp = new(2026, 11, 17, 15, 30, 12, TimeSpan.Zero);

    // One row with the given step and values. The run, iteration, and timestamp are the same for every row.
    private static MeasurementRow Row(string step, long dedicated, long shared, long systemRam, long? elapsedTicks)
    {
        return new MeasurementRow(
            RunId: Run,
            Iteration: Iteration,
            StepName: step,
            TimestampUtc: Timestamp,
            DedicatedVramBytes: dedicated,
            SharedVramBytes: shared,
            SystemRamBytes: systemRam,
            ComfyUiFreeVramBytes: null,
            Elapsed: elapsedTicks is long ticks ? TimeSpan.FromTicks(ticks) : null,
            Notes: string.Empty);
    }

    // A full run: one row per step, in run order. Every number is different from every other, so a reading taken from the
    // wrong row or the wrong field can't match. The last digit of each number says which field it is in. The mapped values
    // are inside HarnessThresholds.Default: about 5.0 and 12.0 billion bytes of dedicated memory, 0.2 billion bytes of
    // shared growth and of eject above the post-free reading, a 5.5 s load, and a 20 s warm generation.
    private static List<MeasurementRow> FullRun()
    {
        return
        [
            Row(RoundTripSteps.Start, 1_000_000_101, 100_000_102, 16_000_000_103, 10_000_104),
            Row(RoundTripSteps.Baseline, 1_100_000_201, 110_000_202, 16_100_000_203, 20_000_204),
            Row(RoundTripSteps.GenerateCold, 9_000_000_301, 120_000_302, 16_200_000_303, 600_000_304),
            Row(RoundTripSteps.GenerateWarm, 9_100_000_401, 130_000_402, 16_300_000_403, 200_000_405),
            Row(RoundTripSteps.AfterFree, 5_000_000_501, 300_000_502, 16_400_000_503, 30_000_504),
            Row(RoundTripSteps.LlmLoaded, 12_000_000_601, 500_000_602, 16_500_000_603, 55_000_604),
            Row(RoundTripSteps.LlmEjected, 5_200_000_701, 310_000_702, 16_600_000_703, 40_000_704),
        ];
    }

    // The readings FullRun() must map to, written as literals from the rows above.
    private static readonly HarnessReadings FullReadings = new()
    {
        DedicatedAfterFreeBytes = 5_000_000_501,
        SharedAfterFreeBytes = 300_000_502,
        DedicatedWithLlmBytes = 12_000_000_601,
        SharedWithLlmBytes = 500_000_602,
        LlmLoadTime = TimeSpan.FromTicks(55_000_604),
        DedicatedAfterEjectBytes = 5_200_000_701,
        WarmGenerationTime = TimeSpan.FromTicks(200_000_405),
    };

    // The full run without the row for one step.
    private static List<MeasurementRow> FullRunWithout(string step)
    {
        List<MeasurementRow> rows = FullRun();
        Assert.Equal(1, rows.RemoveAll(row => row.StepName == step));
        return rows;
    }

    // The full run with one step's row changed by `change`.
    private static List<MeasurementRow> FullRunWith(string step, Func<MeasurementRow, MeasurementRow> change)
    {
        return FullRun().Select(row => row.StepName == step ? change(row) : row).ToList();
    }

    // Checks an ArgumentException naming "rows" whose message starts with the expected text.
    private static void AssertRowsError(IEnumerable<MeasurementRow> rows, string expectedMessage)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>("rows", () => RoundTripReadingsMapper.Map(rows));
        Assert.StartsWith(expectedMessage, ex.Message);
    }

    // Proves each of the seven readings comes from the right step and the right field.
    [Fact]
    public void Map_FullRun_MapsAllSevenReadings()
    {
        Assert.Equal(FullReadings, RoundTripReadingsMapper.Map(FullRun()));
    }

    // Proves a missing after_free row leaves only its two readings null.
    [Fact]
    public void Map_WithoutAfterFree()
    {
        Assert.Equal(
            FullReadings with { DedicatedAfterFreeBytes = null, SharedAfterFreeBytes = null },
            RoundTripReadingsMapper.Map(FullRunWithout(RoundTripSteps.AfterFree)));
    }

    // Proves a missing llm_loaded row leaves only its three readings null.
    [Fact]
    public void Map_WithoutLlmLoaded()
    {
        Assert.Equal(
            FullReadings with { DedicatedWithLlmBytes = null, SharedWithLlmBytes = null, LlmLoadTime = null },
            RoundTripReadingsMapper.Map(FullRunWithout(RoundTripSteps.LlmLoaded)));
    }

    // Proves a missing llm_ejected row leaves only the after-eject reading null.
    [Fact]
    public void Map_WithoutLlmEjected()
    {
        Assert.Equal(
            FullReadings with { DedicatedAfterEjectBytes = null },
            RoundTripReadingsMapper.Map(FullRunWithout(RoundTripSteps.LlmEjected)));
    }

    // Proves a missing generate_warm row leaves only the warm generation time null.
    [Fact]
    public void Map_WithoutGenerateWarm()
    {
        Assert.Equal(
            FullReadings with { WarmGenerationTime = null },
            RoundTripReadingsMapper.Map(FullRunWithout(RoundTripSteps.GenerateWarm)));
    }

    // Proves a generate_warm row with no elapsed time leaves the warm time null instead of reading it as zero, which
    // would pass any time limit.
    [Fact]
    public void Map_GenerateWarmWithoutElapsed_LeavesWarmTimeNull()
    {
        List<MeasurementRow> rows = FullRunWith(RoundTripSteps.GenerateWarm, row => row with { Elapsed = null });

        Assert.Equal(FullReadings with { WarmGenerationTime = null }, RoundTripReadingsMapper.Map(rows));
    }

    // Proves an llm_loaded row with no elapsed time leaves the load time null while its two byte readings are still
    // mapped: the time and the bytes are independent.
    [Fact]
    public void Map_LlmLoadedWithoutElapsed_LeavesLoadTimeNull_ButMapsBytes()
    {
        List<MeasurementRow> rows = FullRunWith(RoundTripSteps.LlmLoaded, row => row with { Elapsed = null });

        Assert.Equal(FullReadings with { LlmLoadTime = null }, RoundTripReadingsMapper.Map(rows));
    }

    // Proves no rows give readings that are all null, not an exception: a run that failed before its first sample still
    // gets evaluated, as "not measured".
    [Fact]
    public void Map_NoRows_AllReadingsNull()
    {
        Assert.Equal(new HarnessReadings(), RoundTripReadingsMapper.Map([]));
    }

    // Proves a null sequence is an ArgumentNullException naming "rows".
    [Fact]
    public void Map_NullRows_Throws()
    {
        Assert.Throws<ArgumentNullException>("rows", () => RoundTripReadingsMapper.Map(null!));
    }

    // Proves a null row inside the sequence is an ArgumentException naming "rows", not a NullReferenceException.
    [Fact]
    public void Map_NullRow_Throws()
    {
        List<MeasurementRow> rows = FullRun();
        rows.Insert(2, null!);

        AssertRowsError(rows, "A row is null.");
    }

    // Proves rows from two runs are refused. The two run ids differ only in letter case, which also proves the
    // comparison is ordinal: a case-insensitive check would treat them as one run.
    [Fact]
    public void Map_RowsFromTwoRuns_Throws()
    {
        List<MeasurementRow> rows = FullRunWith(RoundTripSteps.LlmEjected, row => row with { RunId = Run.ToLowerInvariant() });

        AssertRowsError(rows, "The rows belong to more than one run.");
    }

    // Proves rows from two iterations of the same run are refused, so readings from different repetitions are never mixed.
    [Fact]
    public void Map_RowsFromTwoIterations_Throws()
    {
        List<MeasurementRow> rows = FullRunWith(RoundTripSteps.LlmEjected, row => row with { Iteration = Iteration + 1 });

        AssertRowsError(rows, "The rows belong to more than one iteration.");
    }

    // Proves any repeated step name is refused, naming the step: one the mapper uses (after_free), one it ignores (start),
    // and one that isn't a step at all (something_else). A repeat means the code that produced the rows is wrong.
    [Theory]
    [InlineData("after_free")]
    [InlineData("start")]
    [InlineData("something_else")]
    public void Map_DuplicateStep_Throws(string step)
    {
        // Exactly two rows for the step, whether or not the full run already had one.
        List<MeasurementRow> rows = FullRun();
        rows.RemoveAll(row => row.StepName == step);
        rows.Add(Row(step, 1, 2, 3, 4));
        rows.Add(Row(step, 5, 6, 7, 8));

        AssertRowsError(rows, $"The step \"{step}\" appears more than once.");
    }

    // Proves a step name the mapper doesn't know is ignored, so extra diagnostic samples can sit in the same run.
    [Fact]
    public void Map_UnknownStep_IsIgnored()
    {
        List<MeasurementRow> rows = FullRun();
        rows.Add(Row("extra_sample", 1, 2, 3, 4));

        Assert.Equal(FullReadings, RoundTripReadingsMapper.Map(rows));
    }

    // Proves duplicate detection is ordinal (M3): an "After_Free" row with its own values beside the real "after_free"
    // row is neither a duplicate nor matched, so the readings are exactly the full run's.
    [Fact]
    public void Map_StepNameInAnotherCase_BesideTheRealOne_IsNotADuplicate()
    {
        List<MeasurementRow> rows = FullRun();
        rows.Add(Row("After_Free", 1, 2, 3, 4));

        Assert.Equal(FullReadings, RoundTripReadingsMapper.Map(rows));
    }

    // Proves matching is exact-case (M6): with "after_free" replaced by "After_Free", the two after-free readings are null
    // and the other five are still set.
    [Fact]
    public void Map_StepNameInAnotherCase_InPlaceOfTheRealOne_IsNotMatched()
    {
        List<MeasurementRow> rows = FullRunWith(RoundTripSteps.AfterFree, row => row with { StepName = "After_Free" });

        Assert.Equal(
            FullReadings with { DedicatedAfterFreeBytes = null, SharedAfterFreeBytes = null },
            RoundTripReadingsMapper.Map(rows));
    }

    // Proves row order doesn't matter: the full run in reverse gives the same readings.
    [Fact]
    public void Map_RowsInReverseOrder_SameReadings()
    {
        List<MeasurementRow> rows = FullRun();
        rows.Reverse();

        Assert.Equal(FullReadings, RoundTripReadingsMapper.Map(rows));
    }

    // Proves the mapper's output feeds the evaluator as intended: the full run, which is inside every default limit,
    // passes with no violations.
    [Fact]
    public void MapThenEvaluate_FullRunWithinLimits_NoViolations()
    {
        IReadOnlyList<ThresholdViolation> violations =
            ThresholdEvaluator.Evaluate(RoundTripReadingsMapper.Map(FullRun()), HarnessThresholds.Default);

        Assert.Empty(violations);
    }

    // Proves a run with no rows fails all six rules as "not measured", in rule order, so an empty run can never pass.
    [Fact]
    public void MapThenEvaluate_NoRows_SixNotMeasured()
    {
        IReadOnlyList<ThresholdViolation> violations =
            ThresholdEvaluator.Evaluate(RoundTripReadingsMapper.Map([]), HarnessThresholds.Default);

        Assert.Equal(
            [
                ThresholdRule.DedicatedAfterFree,
                ThresholdRule.DedicatedWithLlm,
                ThresholdRule.SharedGrowthOnLlmLoad,
                ThresholdRule.EjectAboveFree,
                ThresholdRule.LlmLoadTime,
                ThresholdRule.WarmGenerationTime,
            ],
            violations.Select(violation => violation.Rule));
        Assert.All(violations, violation => Assert.Equal(ViolationKind.NotMeasured, violation.Kind));
    }
}
