using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests StageAttemptLimits: each stage's constant is 2, For returns that constant, and an undefined stage type is
/// refused.
/// </summary>
/// <remarks>
/// Interview angle: a policy number with one home. The limits are named constants, so a reader finds the retry policy in
/// one place and a change to it shows in one diff. The expected 2 is written as a literal, so a wrong constant can't pass
/// by checking itself, and the undefined-value test pins the switch's default arm instead of leaving it unexercised.
/// </remarks>
public class StageAttemptLimitsTests
{
    // Proves each stage's constant is 2 and For returns that same constant for its stage.
    [Theory]
    [InlineData(StageType.Refine)]
    [InlineData(StageType.Generate)]
    [InlineData(StageType.Caption)]
    public void For_EachStage_ReturnsItsConstantOfTwo(StageType stage)
    {
        int constant = stage switch
        {
            StageType.Refine => StageAttemptLimits.Refine,
            StageType.Generate => StageAttemptLimits.Generate,
            StageType.Caption => StageAttemptLimits.Caption,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown stage."),
        };

        Assert.Equal(2, constant);
        Assert.Equal(constant, StageAttemptLimits.For(stage));
    }

    // Proves a value outside the three stage types is refused with ArgumentOutOfRangeException naming stage, instead of
    // silently getting some other stage's limit.
    [Fact]
    public void For_UndefinedStage_ThrowsNamingStage()
    {
        Assert.Throws<ArgumentOutOfRangeException>("stage", () => StageAttemptLimits.For((StageType)3));
    }
}
