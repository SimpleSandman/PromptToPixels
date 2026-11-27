namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The stored values of one stage, which <see cref="Job.Restore(JobSnapshot)"/> turns back into a <see cref="JobStage"/>.
/// </summary>
/// <remarks>
/// Every member is required and set by name, so a snapshot is always written with named values and two values of the
/// same type cannot be swapped by position. The sequence is not stored, because it comes from <see cref="Type"/>.
/// </remarks>
public sealed record StageSnapshot
{
    /// <summary>Which stage this is.</summary>
    public required StageType Type { get; init; }

    /// <summary>Where the stage stood.</summary>
    public required StageStatus Status { get; init; }

    /// <summary>How many attempts had started. Must not be negative.</summary>
    public required int AttemptCount { get; init; }

    /// <summary>The error text of the latest attempt that failed with an error, or null.</summary>
    public required string? LastError { get; init; }

    /// <summary>The reason of a flag, or null. Only a <see cref="StageStatus.Failed"/> stage may have one.</summary>
    public required OutOfScopeReason? OutOfScopeReason { get; init; }

    /// <summary>When the latest attempt started, or null.</summary>
    public required DateTimeOffset? StartedAt { get; init; }

    /// <summary>When the stage ended, or null.</summary>
    public required DateTimeOffset? CompletedAt { get; init; }
}
