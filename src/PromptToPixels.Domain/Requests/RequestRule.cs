namespace PromptToPixels.Domain.Requests;

/// <summary>
/// The rule a request for a generation job broke.
/// </summary>
/// <remarks>
/// A rule is a name only. It holds no sentence, because the wording shown to a client belongs to the code that presents
/// the failure.
/// </remarks>
public enum RequestRule
{
    /// <summary>The prompt is null, empty, or only white space.</summary>
    PromptMissing,

    /// <summary>The prompt is longer than <see cref="JobRequestLimits.MaxPromptLength"/>.</summary>
    PromptTooLong,

    /// <summary>The prompt holds the character with code zero.</summary>
    PromptHasNullCharacter,

    /// <summary>The prompt holds a rating tag outside the content scope.</summary>
    PromptHasRatingTag,

    /// <summary>The seed is below <see cref="JobRequestLimits.MinSeed"/>.</summary>
    SeedOutOfRange,

    /// <summary>The workflow name is not one of the allowed names.</summary>
    WorkflowNameUnknown,
}
