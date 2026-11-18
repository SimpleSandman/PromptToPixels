using Microsoft.Extensions.Time.Testing;

namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>
/// The delay function for a test. It does not wait: it writes the call to the shared <see cref="CallLog"/>, keeps the
/// amount it was asked for, and moves the shared fake clock by that amount.
/// </summary>
/// <remarks>
/// Pass <see cref="WaitAsync"/> where the code under test expects its delay function. Because the clock moves by the
/// requested amount, a test can show that an elapsed time does or does not include a delay.
/// </remarks>
internal sealed class FakeDelay
{
    private readonly CallLog _log;
    private readonly FakeTimeProvider _clock;
    private readonly List<TimeSpan> _requested = [];

    /// <summary>Creates the fake over the shared log and clock.</summary>
    public FakeDelay(CallLog log, FakeTimeProvider clock)
    {
        _log = log;
        _clock = clock;
    }

    /// <summary>Every amount that was asked for, in order.</summary>
    public IReadOnlyList<TimeSpan> Requested => _requested;

    /// <summary>Logs the call, keeps the amount, moves the clock by it, and returns a finished task.</summary>
    public Task WaitAsync(TimeSpan amount, CancellationToken ct)
    {
        _log.Record(CallNames.Delay, ct);
        _requested.Add(amount);

        // A delay of zero is still logged and kept, but the clock is left alone: there is nothing to move it by.
        if (amount > TimeSpan.Zero)
        {
            _clock.Advance(amount);
        }

        return Task.CompletedTask;
    }
}
