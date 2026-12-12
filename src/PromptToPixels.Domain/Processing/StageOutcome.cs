namespace PromptToPixels.Domain.Processing;

/// <summary>How one attempt of a stage went, as an <see cref="IStageRunner"/> reports it.</summary>
/// <remarks>
/// Three records derive from it: <see cref="StageSucceeded"/>, <see cref="StageFailed"/>, and <see cref="StageFlagged"/>.
/// The type is left open, as <see cref="Jobs.JobEvent"/> is. <see cref="JobProcessor"/> refuses any other derived type
/// instead of guessing what it means.
/// </remarks>
public abstract record StageOutcome;
