using PromptToPixels.Harness.Measurements;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// What one <see cref="RoundTripRunner"/> run produced: its id, the rows it measured, and how it ended.
/// </summary>
/// <remarks>
/// A run that failed still returns a result, with the rows finished before the failure, so those rows can be written
/// to the run's files. <see cref="RoundTripVerdict.Summarize"/> turns a result into the pass/fail summary. The result
/// holds the exceptions themselves. The summary keeps only the type name of <paramref name="Error"/>.
/// </remarks>
/// <param name="RunId">The run's id, built from <paramref name="StartedUtc"/> by <see cref="RoundTrip.RunId.FromUtc"/>.</param>
/// <param name="StartedUtc">When the run started: the one clock reading taken after the options were checked.</param>
/// <param name="Stack">
/// The stack from the options, with the ComfyUI and PyTorch versions the first sample reported. It is the options' stack
/// unchanged when the run failed before that sample was complete.
/// </param>
/// <param name="Rows">The rows of the steps that finished, in run order. Seven for a full run.</param>
/// <param name="LlmLoadSkipped">
/// True when the run ended on purpose after the fifth row, because dedicated memory after the free was over its limit.
/// </param>
/// <param name="Error">The exception that ended the run early, or null. It is the instance the failing call threw.</param>
/// <param name="CleanupError">The exception from the unload that follows a failed run, or null when that unload worked or was not needed.</param>
public sealed record RoundTripResult(
    string RunId,
    DateTimeOffset StartedUtc,
    RunMetadata Stack,
    IReadOnlyList<MeasurementRow> Rows,
    bool LlmLoadSkipped,
    Exception? Error,
    Exception? CleanupError);
