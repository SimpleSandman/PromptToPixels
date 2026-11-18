using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Maps the measurement rows of one run and one iteration onto the <see cref="HarnessReadings"/> the threshold rules check.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Four steps feed the readings. <see cref="RoundTripSteps.AfterFree"/> gives dedicated and shared memory after
/// /free. <see cref="RoundTripSteps.LlmLoaded"/> gives dedicated and shared memory with the LLM loaded, and its elapsed
/// time is the load time. <see cref="RoundTripSteps.LlmEjected"/> gives dedicated memory after the eject.
/// <see cref="RoundTripSteps.GenerateWarm"/>'s elapsed time is the warm generation time.</item>
/// <item>A missing row leaves its readings null, and a null elapsed time leaves that time null while the same row's
/// byte readings are still mapped. The evaluator then reports "not measured", so a run that stopped early can't pass.</item>
/// <item>The input must be unambiguous: rows from more than one run or iteration, or any step name twice, are refused
/// rather than resolved by picking one row. This holds for every step name, used or not, because a repeated step means
/// the code that produced the rows is wrong.</item>
/// <item>Step names match ordinally, case included, and any other name is ignored. Row order does not matter.</item>
/// <item>No sign check happens here: <see cref="MeasurementRow"/> and <see cref="HarnessReadings"/> already reject
/// negative values.</item>
/// </list>
/// </remarks>
public static class RoundTripReadingsMapper
{
    /// <summary>Maps <paramref name="rows"/> onto readings. No rows gives readings that are all null.</summary>
    /// <param name="rows">The rows of one run and one iteration, in any order.</param>
    /// <returns>The readings. Each one is null when its step is missing (or, for a time, when the step has no elapsed time).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A row is null, the rows belong to more than one run or iteration, or a step name appears more than once. Checked in
    /// that order. <see cref="ArgumentException.ParamName"/> is "rows".
    /// </exception>
    public static HarnessReadings Map(IEnumerable<MeasurementRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // Copied once, so the sequence is enumerated a single time, and every later check sees the same rows.
        List<MeasurementRow> list = [];
        foreach (MeasurementRow row in rows)
        {
            if (row is null)
            {
                throw new ArgumentException("A row is null.", nameof(rows));
            }

            list.Add(row);
        }

        // Ordinal: two run ids that differ only in letter case are two runs, and are not guessed to be one.
        if (list.Select(row => row.RunId).Distinct(StringComparer.Ordinal).Skip(1).Any())
        {
            throw new ArgumentException("The rows belong to more than one run.", nameof(rows));
        }

        if (list.Select(row => row.Iteration).Distinct().Skip(1).Any())
        {
            throw new ArgumentException("The rows belong to more than one iteration.", nameof(rows));
        }

        // Ordinal keys, so "After_Free" beside "after_free" is a different step, not a duplicate.
        Dictionary<string, MeasurementRow> byStep = new(StringComparer.Ordinal);
        foreach (MeasurementRow row in list)
        {
            if (!byStep.TryAdd(row.StepName, row))
            {
                throw new ArgumentException($"The step \"{row.StepName}\" appears more than once.", nameof(rows));
            }
        }

        MeasurementRow? afterFree = byStep.GetValueOrDefault(RoundTripSteps.AfterFree);
        MeasurementRow? llmLoaded = byStep.GetValueOrDefault(RoundTripSteps.LlmLoaded);
        MeasurementRow? llmEjected = byStep.GetValueOrDefault(RoundTripSteps.LlmEjected);
        MeasurementRow? generateWarm = byStep.GetValueOrDefault(RoundTripSteps.GenerateWarm);

        return new HarnessReadings
        {
            DedicatedAfterFreeBytes = afterFree?.DedicatedVramBytes,
            SharedAfterFreeBytes = afterFree?.SharedVramBytes,
            DedicatedWithLlmBytes = llmLoaded?.DedicatedVramBytes,
            SharedWithLlmBytes = llmLoaded?.SharedVramBytes,
            LlmLoadTime = llmLoaded?.Elapsed,
            DedicatedAfterEjectBytes = llmEjected?.DedicatedVramBytes,
            WarmGenerationTime = generateWarm?.Elapsed,
        };
    }
}
