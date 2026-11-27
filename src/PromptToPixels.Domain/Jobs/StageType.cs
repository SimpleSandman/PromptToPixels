namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The three stages of a job, in the order they run.
/// </summary>
/// <remarks>
/// A job always has exactly one stage of each type. A stage's sequence comes from its type: 1 for <see cref="Refine"/>,
/// 2 for <see cref="Generate"/>, and 3 for <see cref="Caption"/>.
/// </remarks>
public enum StageType
{
    /// <summary>The first stage. Optional, and the only stage that can be flagged as out of scope.</summary>
    Refine,

    /// <summary>The second stage. Required: when it fails with no attempts left, the job fails.</summary>
    Generate,

    /// <summary>The third stage. Optional.</summary>
    Caption,
}
