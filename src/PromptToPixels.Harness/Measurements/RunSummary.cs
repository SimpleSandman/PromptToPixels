using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// What one run was, what it measured against, and how it ended. <see cref="RunSummaryWriter"/> writes it as the run's
/// JSON file, next to the CSV of its measurement rows.
/// </summary>
/// <remarks>
/// A plain record with no validation. <see cref="RunSummaryWriter"/> checks the reference-type fields it needs before it
/// writes anything.
/// </remarks>
/// <param name="RunId">The run's id, as built by <see cref="RoundTrip.RunId.FromUtc"/>. It also names the output files.</param>
/// <param name="StartedUtc">When the run started. The writer converts it to UTC.</param>
/// <param name="ForcedFailure">True for a run that was made to fail on purpose.</param>
/// <param name="Stack">The software stack the run measured.</param>
/// <param name="Thresholds">The limits the run was checked against.</param>
/// <param name="Passed">Whether the run passed.</param>
/// <param name="Violations">The violation messages. The writer keeps their order.</param>
/// <param name="LlmLoadSkipped">True when the run skipped loading the LLM.</param>
/// <param name="ErrorType">The type of the error that ended the run, or null when there was none.</param>
public sealed record RunSummary(
    string RunId,
    DateTimeOffset StartedUtc,
    bool ForcedFailure,
    RunMetadata Stack,
    HarnessThresholds Thresholds,
    bool Passed,
    IReadOnlyList<string> Violations,
    bool LlmLoadSkipped,
    string? ErrorType);
