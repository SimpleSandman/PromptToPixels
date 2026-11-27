namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The status of the job itself changed.
/// </summary>
/// <remarks>
/// When one call changes a stage and the job, the stage's entry comes first and this one follows it.
/// </remarks>
/// <param name="From">The job status before the change.</param>
/// <param name="To">The job status after the change.</param>
/// <param name="OccurredAt">When the change happened, at offset zero.</param>
/// <param name="Message">A fixed text that says what happened.</param>
public sealed record JobStatusChanged(JobStatus From, JobStatus To, DateTimeOffset OccurredAt, string Message)
    : JobEvent(OccurredAt, Message);
