using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Turns the result of one round trip into its <see cref="RunSummary"/>: the pass/fail verdict and what goes into the
/// run's JSON file.
/// </summary>
/// <remarks>
/// A pure function: no clock, no disk, and the same input always gives the same summary. The rules are not repeated
/// here. The rows go through <see cref="RoundTripReadingsMapper"/> and <see cref="ThresholdEvaluator"/>, so the verdict
/// can't drift from the rules the rest of the harness uses. A run that stopped early has rows missing, and the
/// evaluator reports the rules that need them as not measured, so such a run can't pass.
/// </remarks>
public static class RoundTripVerdict
{
    /// <summary>Builds the summary of <paramref name="result"/>, judged against <paramref name="thresholds"/>.</summary>
    /// <param name="result">The run's result.</param>
    /// <param name="thresholds">The limits to judge the rows against. They are also recorded in the summary.</param>
    /// <param name="forcedFailure">Whether the run was made to fail on purpose. It is recorded and does not change the verdict.</param>
    /// <returns>
    /// The summary. It passed only when the run has no error and no rule was violated. The violations are the
    /// evaluator's messages, in its order.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> or <paramref name="thresholds"/> is null.</exception>
    public static RunSummary Summarize(RoundTripResult result, HarnessThresholds thresholds, bool forcedFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(thresholds);

        IReadOnlyList<ThresholdViolation> violations =
            ThresholdEvaluator.Evaluate(RoundTripReadingsMapper.Map(result.Rows), thresholds);

        // Copied into an array once, so the summary holds plain text and the pass check below sees the same list.
        string[] messages = [.. violations.Select(violation => violation.Message)];

        return new RunSummary(
            RunId: result.RunId,
            StartedUtc: result.StartedUtc,
            ForcedFailure: forcedFailure,
            Stack: result.Stack,
            Thresholds: thresholds,
            // Both conditions: rows inside every limit do not make up for a run that ended with an error.
            Passed: result.Error is null && messages.Length == 0,
            Violations: messages,
            LlmLoadSkipped: result.LlmLoadSkipped,
            // Only the type name is stored, so the summary never holds an exception message or a stack trace. The
            // cleanup error is not stored at all: the summary has no field for it.
            ErrorType: result.Error?.GetType().FullName);
    }
}
