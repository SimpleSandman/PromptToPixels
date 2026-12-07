namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// A state that <see cref="RepositoryStates.Build(StoredJobState)"/> builds through the job's own methods, so that a
/// round-trip test can store and load a job in each state the methods can reach.
/// </summary>
/// <remarks>
/// Public because public test methods take it as a parameter. <c>At(n)</c> is n seconds after the creation time of
/// JobTestData. No state reaches Cancelled, because no method of the job sets it.
/// </remarks>
public enum StoredJobState
{
    /// <summary>A new job: queued, every stage pending.</summary>
    New,

    /// <summary>Refine started at <c>At(1)</c>.</summary>
    RefineRunning,

    /// <summary>Refine started at <c>At(1)</c> and succeeded at <c>At(2)</c>.</summary>
    RefineSucceeded,

    /// <summary>Refine skipped on request at <c>At(1)</c>, without an attempt.</summary>
    RefineSkippedOnRequest,

    /// <summary>Refine succeeded, then Generate started at <c>At(3)</c>.</summary>
    GenerateRunning,

    /// <summary>As <see cref="GenerateRunning"/>, then Generate succeeded at <c>At(4)</c>.</summary>
    GenerateSucceeded,

    /// <summary>As <see cref="GenerateSucceeded"/>, then Caption started at <c>At(5)</c>.</summary>
    CaptionRunning,

    /// <summary>As <see cref="CaptionRunning"/>, then Caption succeeded at <c>At(6)</c>, which ends the job.</summary>
    AllSucceeded,

    /// <summary>As <see cref="RefineRunning"/>, then Refine failed at <c>At(2)</c> with an attempt left.</summary>
    RefinePendingAfterFailure,

    /// <summary>
    /// As <see cref="RefinePendingAfterFailure"/>, then Refine started at <c>At(3)</c> and failed at <c>At(4)</c> with no
    /// attempt left, so it was skipped.
    /// </summary>
    RefineSkippedAfterFailures,

    /// <summary>
    /// As <see cref="GenerateRunning"/>, then Generate failed at <c>At(4)</c>, started at <c>At(5)</c>, and failed at
    /// <c>At(6)</c>, which fails the job.
    /// </summary>
    GenerateFailed,

    /// <summary>As <see cref="RefineRunning"/>, then Refine was flagged for the content rating at <c>At(2)</c>.</summary>
    FlaggedContentRating,

    /// <summary>As <see cref="RefineRunning"/>, then Refine was flagged as about a real person at <c>At(2)</c>.</summary>
    FlaggedRealPerson,

    /// <summary>As <see cref="GenerateSucceeded"/>, then Caption was skipped on request at <c>At(5)</c>.</summary>
    CaptionSkippedOnRequest,

    /// <summary>
    /// As <see cref="CaptionRunning"/>, then Caption failed at <c>At(6)</c>, started at <c>At(7)</c>, and failed at
    /// <c>At(8)</c>, so it was skipped and the job succeeded.
    /// </summary>
    CaptionSkippedAfterFailures,
}
