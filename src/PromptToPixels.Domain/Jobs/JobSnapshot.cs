namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The stored values of one job, which <see cref="Job.Restore(JobSnapshot)"/> turns back into a <see cref="Job"/>.
/// </summary>
/// <remarks>
/// Every member is required and set by name, so a snapshot is always written with named values. Restore checks only the
/// shape of these values. It does not compare the job status with the stage statuses.
/// </remarks>
public sealed record JobSnapshot
{
    /// <summary>The job's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>Where the job stood.</summary>
    public required JobStatus Status { get; init; }

    /// <summary>The original prompt. Must not be null.</summary>
    public required string OriginalPrompt { get; init; }

    /// <summary>The seed for image generation. Must not be negative.</summary>
    public required long Seed { get; init; }

    /// <summary>The name of the workflow to run. Must not be null.</summary>
    public required string WorkflowName { get; init; }

    /// <summary>Who asked for the job, or null.</summary>
    public required string? RequestedBy { get; init; }

    /// <summary>When the job was created.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the job ended, or null.</summary>
    public required DateTimeOffset? CompletedAt { get; init; }

    /// <summary>The token of the save that stored these values. Must not be null, because a stored job always has one.</summary>
    public required ConcurrencyToken? ConcurrencyToken { get; init; }

    /// <summary>
    /// The stages, in any order. Must hold exactly one entry of each <see cref="StageType"/> and no null entry.
    /// </summary>
    public required IReadOnlyList<StageSnapshot> Stages { get; init; }
}
