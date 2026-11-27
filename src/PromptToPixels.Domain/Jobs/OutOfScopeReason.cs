namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// Why a request was judged to be outside the content scope, recorded when the Refine stage is flagged.
/// </summary>
/// <remarks>
/// A flag is never retried. Retrying a judgment until it passes would defeat it, so a flag fails the stage and the job
/// at once.
/// </remarks>
public enum OutOfScopeReason
{
    /// <summary>The request was judged to be outside the allowed content rating.</summary>
    ContentRating,

    /// <summary>The request was judged to be about a real person.</summary>
    RealPerson,
}
