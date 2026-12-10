using PromptToPixels.Api.Seeds;

namespace PromptToPixels.Api.Tests.Seeds;

/// <summary>A seed source that always returns one value and counts how often it was asked.</summary>
/// <remarks>The count lets a test show that the API asks for a seed only when a request names none.</remarks>
/// <param name="value">The value every call returns.</param>
public sealed class FixedSeedSource(long value) : ISeedSource
{
    // The number of calls so far. Read and written with Interlocked, so the count stays right if two requests run at once.
    private int _calls;

    /// <summary>The value every call returns.</summary>
    public long Value { get; } = value;

    /// <summary>How many times <see cref="Next"/> was called.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Counts the call and returns <see cref="Value"/>.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public long Next()
    {
        Interlocked.Increment(ref _calls);
        return Value;
    }
}
