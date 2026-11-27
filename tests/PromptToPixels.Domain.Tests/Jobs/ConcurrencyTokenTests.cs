using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests ConcurrencyToken equality: two tokens are equal exactly when their values are equal.
/// </summary>
/// <remarks>
/// Interview angle: a value object for an opaque value. Wrapping the raw number in its own type keeps a token from being
/// mixed up with a count or an id, and value equality is all a storage layer needs to compare one save with another.
/// The type declares no operator of its own, which is checked by reading the code.
/// </remarks>
public class ConcurrencyTokenTests
{
    // Proves equality follows the value through Equals, == and !=, and that equal tokens hash alike.
    [Theory]
    [InlineData(42u, 42u, true)]
    [InlineData(42u, 43u, false)]
    public void Equality_FollowsValue(uint first, uint second, bool expectedEqual)
    {
        ConcurrencyToken left = new(first);
        ConcurrencyToken right = new(second);

        Assert.Equal(expectedEqual, left.Equals(right));
        Assert.Equal(expectedEqual, left == right);
        Assert.Equal(!expectedEqual, left != right);
        if (expectedEqual)
        {
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }
}
