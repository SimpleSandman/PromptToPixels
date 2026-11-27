namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The status of one stage changed.
/// </summary>
/// <param name="Stage">The stage that changed.</param>
/// <param name="From">The stage status before the change.</param>
/// <param name="To">The stage status after the change.</param>
/// <param name="OccurredAt">When the change happened, at offset zero.</param>
/// <param name="Message">A fixed text that says what happened.</param>
public sealed record StageStatusChanged(
    StageType Stage,
    StageStatus From,
    StageStatus To,
    DateTimeOffset OccurredAt,
    string Message)
    : JobEvent(OccurredAt, Message);
