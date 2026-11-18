using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Integrations.LmStudio;

namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>
/// An <see cref="ILmStudioController"/> that starts no process. It writes every call to the shared
/// <see cref="CallLog"/> and moves the shared fake clock by a set amount for each call.
/// </summary>
/// <remarks>
/// The load moves the clock by one amount and returns a different one. A caller that records the returned duration and
/// a caller that measures the call with the clock therefore get different numbers, and a test can tell which one the
/// code under test did. <see cref="GetLoadedModelsAsync"/> always throws: the code under test never lists models itself.
/// A call that throws does not move the clock.
/// </remarks>
internal sealed class FakeLmStudioController : ILmStudioController
{
    private readonly CallLog _log;
    private readonly FakeTimeProvider _clock;

    /// <summary>Creates the fake over the shared log and clock.</summary>
    public FakeLmStudioController(CallLog log, FakeTimeProvider clock)
    {
        _log = log;
        _clock = clock;
    }

    /// <summary>How far each <see cref="LoadModelAsync"/> call moves the clock.</summary>
    public required TimeSpan LoadDuration { get; init; }

    /// <summary>What each <see cref="LoadModelAsync"/> call returns. Different from <see cref="LoadDuration"/> on purpose.</summary>
    public required TimeSpan ReportedLoadTime { get; init; }

    /// <summary>How far each <see cref="UnloadAllAsync"/> call moves the clock.</summary>
    public required TimeSpan UnloadDuration { get; init; }

    // Never expected. It is still logged before it throws, so an unexpected call is visible in the log too.
    public Task<IReadOnlyList<LoadedModel>> GetLoadedModelsAsync(CancellationToken ct)
    {
        _log.Record(CallNames.GetLoadedModels, ct);
        throw new InvalidOperationException("GetLoadedModelsAsync was not expected to be called.");
    }

    public Task<TimeSpan> LoadModelAsync(CancellationToken ct)
    {
        _log.Record(CallNames.Load, ct);
        _clock.Advance(LoadDuration);
        return Task.FromResult(ReportedLoadTime);
    }

    // Returns 1 as the number of models that were listed. The code under test does not use the number.
    public Task<int> UnloadAllAsync(CancellationToken ct)
    {
        _log.Record(CallNames.UnloadAll, ct);
        _clock.Advance(UnloadDuration);
        return Task.FromResult(1);
    }
}
