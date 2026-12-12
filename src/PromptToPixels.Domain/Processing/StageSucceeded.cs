namespace PromptToPixels.Domain.Processing;

/// <summary>The attempt did its work.</summary>
/// <remarks>It carries no data: what the stage produced is not part of the outcome.</remarks>
public sealed record StageSucceeded : StageOutcome;
