using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RoundTripVerdict.Summarize: when a run passes, where the violations come from, what is kept of an error, and
/// which values are copied from the result and from the arguments.
/// </summary>
/// <remarks>
/// Interview angle: keeping the verdict a pure function. Summarize takes a result and limits and returns a summary, with
/// no clock and no disk, so every case here is a hand-built result and one call. Two things can fail a run, a violated
/// rule and an error, and the tests take them one at a time: rows over a limit with no error, and rows inside every
/// limit with an error. The violations are compared with what the mapper and the evaluator give for the same rows,
/// because the verdict must use those rules and not a copy of them.
/// </remarks>
public class RoundTripVerdictTests
{
    private const string Run = "20261118T120000Z";

    private static readonly DateTimeOffset Started = new(2026, 11, 18, 12, 0, 0, 500, TimeSpan.Zero);

    private static readonly RunMetadata Stack = new(
        DriverVersion: "test-driver 1.0",
        ComfyUiVersion: "comfyui-version-1",
        PyTorchVersion: "pytorch-version-1",
        LlmRuntime: "test-runtime",
        LlmRuntimeVersion: "2.0",
        ModelKey: "test/model",
        ContextLength: 4096);

    // One row of the run. System RAM, ComfyUI's free VRAM, and the notes play no part in the verdict.
    private static MeasurementRow Row(string step, long dedicated, long shared, TimeSpan? elapsed)
    {
        return new MeasurementRow(Run, 1, step, Started, dedicated, shared, 16_000_000_000, null, elapsed, string.Empty);
    }

    // Seven rows inside every default limit: 5.0 billion bytes of dedicated memory after the free (limit 5.5 GB), 12.0
    // billion with the LLM (limit 12.5 GB), 0.2 billion of shared growth and of eject above the free (limits 0.5 GB),
    // a 5 s load (limit 8 s), and a 20 s warm generation (limit 22 s).
    private static List<MeasurementRow> RowsWithinLimits()
    {
        return
        [
            Row(RoundTripSteps.Start, 1_000_000_000, 100_000_000, null),
            Row(RoundTripSteps.Baseline, 1_100_000_000, 110_000_000, null),
            Row(RoundTripSteps.GenerateCold, 9_000_000_000, 120_000_000, TimeSpan.FromSeconds(24)),
            Row(RoundTripSteps.GenerateWarm, 9_100_000_000, 130_000_000, TimeSpan.FromSeconds(20)),
            Row(RoundTripSteps.AfterFree, 5_000_000_000, 300_000_000, TimeSpan.FromMilliseconds(300)),
            Row(RoundTripSteps.LlmLoaded, 12_000_000_000, 500_000_000, TimeSpan.FromSeconds(5)),
            Row(RoundTripSteps.LlmEjected, 5_200_000_000, 310_000_000, TimeSpan.FromSeconds(1)),
        ];
    }

    // A result with the given rows. No error and no skipped load unless the test says so.
    private static RoundTripResult Result(IReadOnlyList<MeasurementRow> rows, Exception? error = null, bool llmLoadSkipped = false)
    {
        return new RoundTripResult(Run, Started, Stack, rows, llmLoadSkipped, error, CleanupError: null);
    }

    // Proves the passing case: seven rows inside every limit and no error give Passed, no violations, and no error type.
    [Fact]
    public void Summarize_FullRunWithinLimits_Passes()
    {
        RunSummary summary = RoundTripVerdict.Summarize(Result(RowsWithinLimits()), HarnessThresholds.Default, forcedFailure: false);

        Assert.True(summary.Passed);
        Assert.Empty(summary.Violations);
        Assert.Null(summary.ErrorType);
    }

    // Proves a violated rule fails the run and that the violations are the evaluator's own messages for the mapped rows:
    // a warm generation one tick over the 22 s limit gives exactly one violation, with the evaluator's text.
    [Fact]
    public void Summarize_WarmTimeOverLimit_FailsWithTheEvaluatorMessages()
    {
        List<MeasurementRow> rows = RowsWithinLimits()
            .Select(row => row.StepName == RoundTripSteps.GenerateWarm
                ? row with { Elapsed = TimeSpan.FromSeconds(22) + TimeSpan.FromTicks(1) }
                : row)
            .ToList();

        RunSummary summary = RoundTripVerdict.Summarize(Result(rows), HarnessThresholds.Default, forcedFailure: false);

        Assert.False(summary.Passed);
        Assert.Single(summary.Violations);
        Assert.Equal(
            ThresholdEvaluator.Evaluate(RoundTripReadingsMapper.Map(rows), HarnessThresholds.Default).Select(violation => violation.Message),
            summary.Violations);
    }

    // Proves a run with no rows cannot pass: all six rules are reported, with the evaluator's messages for empty
    // readings, in its order.
    [Fact]
    public void Summarize_NoRows_SixNotMeasuredViolations()
    {
        RunSummary summary = RoundTripVerdict.Summarize(Result([]), HarnessThresholds.Default, forcedFailure: false);

        Assert.False(summary.Passed);
        Assert.Equal(6, summary.Violations.Count);
        Assert.Equal(
            ThresholdEvaluator.Evaluate(new HarnessReadings(), HarnessThresholds.Default).Select(violation => violation.Message),
            summary.Violations);
    }

    // Proves an error alone fails the run: with rows inside every limit there are no violations, but Passed is false,
    // and the error type is the exception type's full name (with its namespace, without its message).
    [Fact]
    public void Summarize_ErrorWithRowsWithinLimits_FailsWithErrorType()
    {
        RoundTripResult result = Result(RowsWithinLimits(), error: new TimeoutException("planned failure"));

        RunSummary summary = RoundTripVerdict.Summarize(result, HarnessThresholds.Default, forcedFailure: false);

        Assert.False(summary.Passed);
        Assert.Empty(summary.Violations);
        Assert.Equal("System.TimeoutException", summary.ErrorType);
    }

    // Proves LlmLoadSkipped is copied from the result, for both values.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Summarize_LlmLoadSkipped_IsCopied(bool llmLoadSkipped)
    {
        RoundTripResult result = Result(RowsWithinLimits(), llmLoadSkipped: llmLoadSkipped);

        RunSummary summary = RoundTripVerdict.Summarize(result, HarnessThresholds.Default, forcedFailure: false);

        Assert.Equal(llmLoadSkipped, summary.LlmLoadSkipped);
    }

    // Proves ForcedFailure is copied from the argument, for both values.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Summarize_ForcedFailure_IsCopied(bool forcedFailure)
    {
        RunSummary summary = RoundTripVerdict.Summarize(Result(RowsWithinLimits()), HarnessThresholds.Default, forcedFailure);

        Assert.Equal(forcedFailure, summary.ForcedFailure);
    }

    // Proves the run id, start time, and stack come from the result, and the thresholds are the instance passed in
    // (here a changed copy of the defaults, so it can't be mistaken for them).
    [Fact]
    public void Summarize_CopiesRunIdStartStackAndThresholds()
    {
        RoundTripResult result = Result(RowsWithinLimits());
        HarnessThresholds thresholds = HarnessThresholds.Default with { MaxLlmLoadTime = TimeSpan.FromSeconds(9) };

        RunSummary summary = RoundTripVerdict.Summarize(result, thresholds, forcedFailure: false);

        Assert.Equal(Run, summary.RunId);
        Assert.Equal(Started, summary.StartedUtc);
        Assert.Same(Stack, summary.Stack);
        Assert.Same(thresholds, summary.Thresholds);
    }

    // Proves a null result is an ArgumentNullException naming "result".
    [Fact]
    public void Summarize_NullResult_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            "result",
            () => RoundTripVerdict.Summarize(null!, HarnessThresholds.Default, forcedFailure: false));
    }

    // Proves null thresholds are an ArgumentNullException naming "thresholds".
    [Fact]
    public void Summarize_NullThresholds_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            "thresholds",
            () => RoundTripVerdict.Summarize(Result(RowsWithinLimits()), null!, forcedFailure: false));
    }
}
