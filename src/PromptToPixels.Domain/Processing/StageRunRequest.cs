using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Domain.Processing;

/// <summary>The values of one attempt of one stage, as an <see cref="IStageRunner"/> gets them.</summary>
/// <remarks>
/// The request holds copies of values, never the job, so a runner cannot change the job. Every member is required and set
/// by name, as in <see cref="JobSnapshot"/>, so two values of the same type cannot be swapped by position.
/// </remarks>
public sealed record StageRunRequest
{
    /// <summary>The id of the job the attempt belongs to.</summary>
    public required Guid JobId { get; init; }

    /// <summary>The stage to run.</summary>
    public required StageType Stage { get; init; }

    /// <summary>The number of this attempt, counted from 1: the stage's attempt count after its start.</summary>
    public required int Attempt { get; init; }

    /// <summary>The job's original prompt, exactly as it was given.</summary>
    public required string OriginalPrompt { get; init; }

    /// <summary>The job's seed for image generation.</summary>
    public required long Seed { get; init; }

    /// <summary>The name of the job's workflow.</summary>
    public required string WorkflowName { get; init; }
}
