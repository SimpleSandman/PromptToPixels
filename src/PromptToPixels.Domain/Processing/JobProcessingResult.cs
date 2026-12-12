namespace PromptToPixels.Domain.Processing;

/// <summary>What a call of <see cref="JobProcessor.ProcessAsync"/> did with one job.</summary>
/// <remarks>
/// Only <see cref="Finished"/> means that stages ran. The other three are refusals: no runner was called and nothing was
/// saved.
/// </remarks>
public enum JobProcessingResult
{
    /// <summary>Stages ran, and each outcome was saved, until the job named no next stage.</summary>
    Finished,

    /// <summary>No stored job has the id.</summary>
    NotFound,

    /// <summary>The job names no next stage, and its status is Succeeded, Failed, or Cancelled.</summary>
    AlreadyFinished,

    /// <summary>The job names no next stage, and its status is not final, as when a stage is stored as running.</summary>
    NothingToStart,
}
