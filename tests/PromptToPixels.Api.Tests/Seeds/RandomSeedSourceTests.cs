using PromptToPixels.Api.Seeds;

using Xunit;

namespace PromptToPixels.Api.Tests.Seeds;

/// <summary>Tests RandomSeedSource: every seed it gives is a valid seed.</summary>
/// <remarks>
/// Interview angle: testing a random value by its range, not its value. A random source cannot be pinned to an output,
/// but its contract can: every seed must pass the validator's lower limit, and none can pass the largest long. A
/// thousand calls make a negative value very unlikely to slip through.
/// </remarks>
public class RandomSeedSourceTests
{
    // Proves 1,000 calls each give a value from 0 to the largest long.
    [Fact]
    public void Next_ThousandCalls_EachInSeedRange()
    {
        RandomSeedSource source = new();

        long[] seeds = [.. Enumerable.Range(0, 1000).Select(_ => source.Next())];

        Assert.All(seeds, static seed => Assert.InRange(seed, 0L, long.MaxValue));
    }
}
