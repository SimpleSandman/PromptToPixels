using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Integrations.ComfyUi;

namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>
/// An <see cref="IComfyUiClient"/> that sends nothing. It writes every call to the shared <see cref="CallLog"/>, moves
/// the shared fake clock by a set amount for each call, and keeps what it was given.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Each call "takes" as long as its duration says, by moving the clock. So elapsed times in a test are exact and
/// no test waits in real time.</item>
/// <item>Each stats call returns the next set of stats, and each submit returns a new prompt id, so a row built from
/// the wrong sample, or a wait on the wrong prompt, cannot go unnoticed.</item>
/// <item>A planned failure is thrown from the call itself, not through the returned task. The runner awaits each call
/// where it makes it, so both look the same to it. A call that throws does not move the clock.</item>
/// <item><see cref="GetHistoryAsync"/> always throws: the code under test polls through
/// <see cref="WaitForCompletionAsync"/> only.</item>
/// </list>
/// </remarks>
internal sealed class FakeComfyUiClient : IComfyUiClient
{
    private readonly CallLog _log;
    private readonly FakeTimeProvider _clock;
    private readonly List<SystemStats> _stats;
    private readonly List<string> _submittedGraphs = [];
    private readonly List<WaitCall> _waits = [];

    /// <summary>One <see cref="WaitForCompletionAsync"/> call as it arrived.</summary>
    public sealed record WaitCall(string PromptId, TimeSpan PollInterval, TimeSpan Timeout);

    /// <summary>Creates the fake over the shared log and clock.</summary>
    /// <param name="log">The scenario's shared call log.</param>
    /// <param name="clock">The scenario's shared fake clock.</param>
    /// <param name="stats">The stats to return, one for each call of <see cref="GetSystemStatsAsync"/>, in order.</param>
    public FakeComfyUiClient(CallLog log, FakeTimeProvider clock, IEnumerable<SystemStats> stats)
    {
        _log = log;
        _clock = clock;
        _stats = [.. stats];
    }

    /// <summary>How far each <see cref="GetSystemStatsAsync"/> call moves the clock.</summary>
    public required TimeSpan StatsDuration { get; init; }

    /// <summary>How far each <see cref="FreeAsync"/> call moves the clock.</summary>
    public required TimeSpan FreeDuration { get; init; }

    /// <summary>How far each <see cref="SubmitPromptAsync"/> call moves the clock.</summary>
    public required TimeSpan SubmitDuration { get; init; }

    /// <summary>How far each <see cref="WaitForCompletionAsync"/> call moves the clock: one entry for each call, in order.</summary>
    public required IReadOnlyList<TimeSpan> WaitDurations { get; init; }

    /// <summary>Every graph that was submitted, in order.</summary>
    public IReadOnlyList<string> SubmittedGraphs => _submittedGraphs;

    /// <summary>Every wait that was asked for, in order.</summary>
    public IReadOnlyList<WaitCall> Waits => _waits;

    /// <summary>Replaces the stats one sample returns. <paramref name="sample"/> counts from 1.</summary>
    public void SetStats(int sample, SystemStats stats)
    {
        _stats[sample - 1] = stats;
    }

    // Returns "prompt-1" for the first submit, "prompt-2" for the second, and so on.
    public Task<string> SubmitPromptAsync(string workflowJson, CancellationToken ct)
    {
        int call = _log.Record(CallNames.Submit, ct);
        _submittedGraphs.Add(workflowJson);
        _clock.Advance(SubmitDuration);
        return Task.FromResult($"prompt-{call}");
    }

    // Never expected. It is still logged before it throws, so an unexpected call is visible in the log too.
    public Task<HistoryEntry?> GetHistoryAsync(string promptId, CancellationToken ct)
    {
        _log.Record(CallNames.GetHistory, ct);
        throw new InvalidOperationException("GetHistoryAsync was not expected to be called.");
    }

    // Returns a succeeded entry for the prompt it was asked about. A call beyond the configured durations throws, so
    // a third generation fails loudly instead of getting a made-up duration.
    public Task<HistoryEntry> WaitForCompletionAsync(string promptId, TimeSpan pollInterval, TimeSpan timeout, CancellationToken ct)
    {
        int call = _log.Record(CallNames.Wait, ct);
        _waits.Add(new WaitCall(promptId, pollInterval, timeout));

        if (call > WaitDurations.Count)
        {
            throw new InvalidOperationException($"No wait duration left for call {call}.");
        }

        _clock.Advance(WaitDurations[call - 1]);
        return Task.FromResult(new HistoryEntry(promptId, Completed: true, StatusText: "success", Images: []));
    }

    public Task FreeAsync(CancellationToken ct)
    {
        _log.Record(CallNames.Free, ct);
        _clock.Advance(FreeDuration);
        return Task.CompletedTask;
    }

    // Returns the stats of this call's sample. A call beyond the configured samples throws, so an extra sample fails
    // loudly instead of getting made-up numbers.
    public Task<SystemStats> GetSystemStatsAsync(CancellationToken ct)
    {
        int call = _log.Record(CallNames.Stats, ct);

        if (call > _stats.Count)
        {
            throw new InvalidOperationException($"No system stats left for call {call}.");
        }

        _clock.Advance(StatsDuration);
        return Task.FromResult(_stats[call - 1]);
    }
}
