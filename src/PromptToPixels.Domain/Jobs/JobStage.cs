namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// One stage of a job: its type, its place in the order, its status, and what its attempts left behind.
/// </summary>
/// <remarks>
/// Only <see cref="Job"/> creates or changes a stage. The constructor and the methods that change a stage are internal,
/// and no property has a public setter, so other code cannot move a stage without the job recording the change.
/// </remarks>
public sealed class JobStage
{
    // Job is the only caller. Create passes a pending stage, and Restore passes the stored values. Every time is already
    // at offset zero, and the sequence comes from the stage type, never from the caller of Job.
    internal JobStage(
        StageType type,
        int sequence,
        StageStatus status,
        int attemptCount,
        string? lastError,
        OutOfScopeReason? outOfScopeReason,
        DateTimeOffset? startedAt,
        DateTimeOffset? completedAt)
    {
        Type = type;
        Sequence = sequence;
        Status = status;
        AttemptCount = attemptCount;
        LastError = lastError;
        OutOfScopeReason = outOfScopeReason;
        StartedAt = startedAt;
        CompletedAt = completedAt;
    }

    /// <summary>Which stage this is.</summary>
    public StageType Type { get; }

    /// <summary>The stage's place in the order: 1 for Refine, 2 for Generate, 3 for Caption.</summary>
    public int Sequence { get; }

    /// <summary>Where the stage stands.</summary>
    public StageStatus Status { get; private set; }

    /// <summary>How many attempts have started. A flag or a skip does not change it.</summary>
    public int AttemptCount { get; private set; }

    /// <summary>
    /// The error text of the latest attempt that failed with an error, exactly as it was given, or null when none has.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>Why the stage was flagged as out of scope, or null when it was not flagged.</summary>
    public OutOfScopeReason? OutOfScopeReason { get; private set; }

    /// <summary>When the latest attempt started, at offset zero, or null when no attempt has started.</summary>
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>
    /// When the stage succeeded, failed, or was skipped, at offset zero, or null while it has not ended.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    // Sets the status. Job.MoveStage is the only caller, and it records the change, so no stage status changes without
    // its entry in the job's pending events.
    internal void MoveTo(StageStatus status)
    {
        Status = status;
    }

    // Counts a new attempt and replaces the start time of an earlier one. The error text of that attempt is kept.
    internal void BeginAttempt(DateTimeOffset at)
    {
        AttemptCount++;
        StartedAt = at;
    }

    // Keeps the error text of a failed attempt, replacing an older one.
    internal void RecordError(string error)
    {
        LastError = error;
    }

    // Keeps the reason of a flag.
    internal void RecordReason(OutOfScopeReason reason)
    {
        OutOfScopeReason = reason;
    }

    // Sets the time the stage ended.
    internal void Complete(DateTimeOffset at)
    {
        CompletedAt = at;
    }
}
