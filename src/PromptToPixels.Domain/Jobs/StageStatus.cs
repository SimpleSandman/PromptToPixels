namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// Where one stage of a job stands.
/// </summary>
public enum StageStatus
{
    /// <summary>Waiting for its first attempt, or for another attempt after a failed one.</summary>
    Pending,

    /// <summary>An attempt is under way.</summary>
    Running,

    /// <summary>An attempt succeeded.</summary>
    Succeeded,

    /// <summary>
    /// Ended without a result: Generate failed with no attempts left, or Refine was flagged as out of scope.
    /// </summary>
    Failed,

    /// <summary>
    /// An optional stage that will not run: it was skipped before an attempt, or its last attempt failed.
    /// </summary>
    Skipped,
}
