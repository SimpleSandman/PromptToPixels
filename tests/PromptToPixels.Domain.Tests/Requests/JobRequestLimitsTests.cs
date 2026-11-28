using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests JobRequestLimits: the prompt limit, the smallest seed, and the largest seed.
/// </summary>
/// <remarks>
/// Interview angle: request limits with one home. The validator reads these constants instead of repeating the
/// numbers, so a later change to a limit shows in one diff. The expected values are written as literals, so a wrong
/// constant can't pass by checking itself.
/// </remarks>
public class JobRequestLimitsTests
{
    // Proves the prompt limit is 2000, the smallest seed is 0, and the largest seed is 9223372036854775807, the largest
    // long, each written as a literal.
    [Fact]
    public void Constants_AreTwoThousandZeroAndLargestLong()
    {
        Assert.Equal(2000, JobRequestLimits.MaxPromptLength);
        Assert.Equal(0L, JobRequestLimits.MinSeed);
        Assert.Equal(9223372036854775807L, JobRequestLimits.MaxSeed);
    }
}
