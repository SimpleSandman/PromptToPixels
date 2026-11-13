namespace PromptToPixels.Harness.Thresholds;

/// <summary>Why a rule failed.</summary>
public enum ViolationKind
{
    /// <summary>The reading was present and above the limit.</summary>
    OverLimit,

    /// <summary>A reading the rule needs was missing, so the rule couldn't pass.</summary>
    NotMeasured,
}

/// <summary>
/// One failed rule, with a message a person can read in a log.
/// </summary>
/// <param name="Rule">Which rule failed.</param>
/// <param name="Kind">Whether the reading was over the limit or missing.</param>
/// <param name="Message">What failed and by how much. Byte and tick counts are included so even a 1-unit overage shows.</param>
public sealed record ThresholdViolation(ThresholdRule Rule, ViolationKind Kind, string Message);