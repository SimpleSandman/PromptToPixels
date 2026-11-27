namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// Where a generation job stands as a whole.
/// </summary>
/// <remarks>
/// <see cref="Succeeded"/>, <see cref="Failed"/>, and <see cref="Cancelled"/> are terminal. A job in one of them accepts
/// no further stage change, and its <see cref="Job.NextStage"/> is null.
/// </remarks>
public enum JobStatus
{
    /// <summary>Created, and no stage has started or been skipped yet.</summary>
    Queued,

    /// <summary>A stage has started or been skipped, and the job has not ended.</summary>
    Running,

    /// <summary>Every stage succeeded or was skipped. Terminal.</summary>
    Succeeded,

    /// <summary>The Generate stage failed with no attempts left, or the Refine stage was flagged as out of scope. Terminal.</summary>
    Failed,

    /// <summary>
    /// Terminal. A status value only: no method sets it, because a job cannot be cancelled yet. A rebuilt job can hold it.
    /// </summary>
    Cancelled,
}
