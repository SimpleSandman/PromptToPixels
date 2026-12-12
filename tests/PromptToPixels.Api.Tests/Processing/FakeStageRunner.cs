using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// A stage runner that answers from a script instead of doing work: each stage has a queue of <see cref="FakeStep"/>
/// values, and every request is recorded.
/// </summary>
/// <remarks>
/// <para>
/// Written by hand, with no mocking package. A call takes the next step of its stage, or a default step that succeeds at
/// once when the queue is empty. A step's duration advances the test's fake clock instead of waiting, so a test can name
/// the exact start and end time of every stage.
/// </para>
/// <para>
/// The fake is not safe for use from two threads. The job processor calls it one call at a time, and nothing else does.
/// </para>
/// </remarks>
public sealed class FakeStageRunner : IStageRunner
{
    // The test's fake clock, advanced by each step's duration.
    private readonly FakeTimeProvider _clock;

    // The scripted steps of each stage, in the order they were added. A stage with no entry answers the default.
    private readonly Dictionary<StageType, Queue<FakeStep>> _scripts = new();

    // Every request received, in call order.
    private readonly List<StageRunRequest> _calls = [];

    /// <summary>Creates a fake with no script on the test's fake clock.</summary>
    /// <param name="clock">The clock that each step's duration advances.</param>
    /// <exception cref="ArgumentNullException"><paramref name="clock"/> is null. The exception names it.</exception>
    public FakeStageRunner(FakeTimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        Calls = _calls.AsReadOnly();
    }

    /// <summary>Every request the fake received, in call order, including calls that threw.</summary>
    public IReadOnlyList<StageRunRequest> Calls { get; }

    /// <summary>Adds steps to the end of a stage's queue.</summary>
    /// <param name="stage">The stage whose calls take these steps.</param>
    /// <param name="steps">The steps, in the order the calls take them.</param>
    public void Script(StageType stage, params FakeStep[] steps)
    {
        if (!_scripts.TryGetValue(stage, out Queue<FakeStep>? queue))
        {
            queue = new Queue<FakeStep>();
            _scripts.Add(stage, queue);
        }

        foreach (FakeStep step in steps)
        {
            queue.Enqueue(step);
        }
    }

    /// <summary>
    /// Records the request, takes the stage's next step, runs its callback, checks the token, advances the clock, and
    /// then throws the step's exception or returns its outcome.
    /// </summary>
    /// <param name="request">The values of the attempt.</param>
    /// <param name="cancellationToken">Checked after the callback, so a callback can cancel the call.</param>
    /// <returns>The step's outcome, which is null for a step scripted to return nothing.</returns>
    public async Task<StageOutcome> RunAsync(StageRunRequest request, CancellationToken cancellationToken)
    {
        _calls.Add(request);

        FakeStep step = _scripts.TryGetValue(request.Stage, out Queue<FakeStep>? queue)
            && queue.TryDequeue(out FakeStep? next)
            ? next
            : new FakeStep();

        if (step.During is not null)
        {
            await step.During(request);
        }

        // After the callback, so a callback that cancels the token stops the call before the clock moves.
        cancellationToken.ThrowIfCancellationRequested();

        if (step.Duration > TimeSpan.Zero)
        {
            _clock.Advance(step.Duration);
        }

        if (step.Exception is not null)
        {
            throw step.Exception;
        }

        // A null outcome is passed on on purpose, so a test can show what the processor does with a broken contract.
        return step.Outcome!;
    }
}
