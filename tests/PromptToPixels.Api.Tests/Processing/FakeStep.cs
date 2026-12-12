using PromptToPixels.Domain.Processing;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>One scripted answer of <see cref="FakeStageRunner"/>: what one call returns, how long it takes, and what runs
/// during it.</summary>
/// <remarks>
/// Every member is set by name and has a default, so a test names only what it changes. A step with no member set answers
/// <see cref="StageSucceeded"/> at once.
/// </remarks>
public sealed record FakeStep
{
    /// <summary>The outcome the call returns. A new <see cref="StageSucceeded"/> by default. Null for a runner that returns
    /// nothing.</summary>
    public StageOutcome? Outcome { get; init; } = new StageSucceeded();

    /// <summary>How far the call advances the fake clock. Zero by default, which leaves the clock as it is.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>The exception the call throws instead of returning, or null for none, the default.</summary>
    public Exception? Exception { get; init; }

    /// <summary>
    /// Runs during the call, with the call's request, before the cancellation check and the clock advance. Null for
    /// none, the default.
    /// </summary>
    public Func<StageRunRequest, Task>? During { get; init; }
}
