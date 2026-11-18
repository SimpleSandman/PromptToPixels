using PromptToPixels.Integrations.SystemMemory;

namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>
/// An <see cref="ISystemMemoryReader"/> that asks the operating system nothing. It writes every call to the shared
/// <see cref="CallLog"/> and returns the next reading of a fixed list.
/// </summary>
/// <remarks>
/// Every read returns a different reading, so a row built from another step's sample cannot match. A read beyond the
/// list throws, so an extra sample fails loudly instead of getting made-up numbers. The read takes no time: it does not
/// move the clock.
/// </remarks>
internal sealed class FakeSystemMemoryReader : ISystemMemoryReader
{
    private readonly CallLog _log;
    private readonly List<SystemMemoryReading> _readings;

    /// <summary>Creates the fake over the shared log.</summary>
    /// <param name="log">The scenario's shared call log.</param>
    /// <param name="readings">The readings to return, one for each call of <see cref="Read"/>, in order.</param>
    public FakeSystemMemoryReader(CallLog log, IEnumerable<SystemMemoryReading> readings)
    {
        _log = log;
        _readings = [.. readings];
    }

    public SystemMemoryReading Read()
    {
        // Read takes no token, so the entry has none.
        int call = _log.Record(CallNames.MemoryRead, token: null);

        if (call > _readings.Count)
        {
            throw new InvalidOperationException($"No system memory reading left for call {call}.");
        }

        return _readings[call - 1];
    }
}
