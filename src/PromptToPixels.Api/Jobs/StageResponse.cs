namespace PromptToPixels.Api.Jobs;

/// <summary>One stage of a job in the job body.</summary>
/// <param name="Type">The stage: refine, generate, or caption.</param>
/// <param name="Status">The stage's status: pending, running, succeeded, failed, or skipped.</param>
/// <param name="AttemptCount">How many attempts have started.</param>
/// <param name="StartedAt">When the latest attempt started, or null when none has.</param>
/// <param name="CompletedAt">When the stage ended, or null while it has not.</param>
/// <param name="DurationMs">
/// Whole milliseconds from <paramref name="StartedAt"/> to <paramref name="CompletedAt"/>, or null when either is null
/// or the end is before the start. See <see cref="JobResponseMapper.DurationMs"/>.
/// </param>
public sealed record StageResponse(
    string Type,
    string Status,
    int AttemptCount,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    long? DurationMs);
