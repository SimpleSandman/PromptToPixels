namespace PromptToPixels.Domain.Processing;

/// <summary>
/// Does the work of one attempt of one stage, such as a call to an image or a language model backend, and reports how it
/// went.
/// </summary>
/// <remarks>
/// An implementation returns one of the three outcomes: <see cref="StageSucceeded"/>, <see cref="StageFailed"/> with an
/// error text, or <see cref="StageFlagged"/> with a reason. It throws only when the work failed in a way it could not
/// report as an outcome. <see cref="JobProcessor"/> counts such an exception as a failed attempt, and it stops with an
/// exception of its own when a runner returns no outcome or an outcome of any other type.
/// </remarks>
public interface IStageRunner
{
    /// <summary>Runs one attempt of one stage.</summary>
    /// <param name="request">The values of the attempt.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The outcome of the attempt. Never null.</returns>
    Task<StageOutcome> RunAsync(StageRunRequest request, CancellationToken cancellationToken);
}
