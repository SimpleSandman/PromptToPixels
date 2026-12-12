using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Processing;

/// <summary>
/// Tests the checked outcomes: StageFailed keeps its error text and refuses a missing or blank one, and StageFlagged keeps
/// its reason and refuses a value outside the enum, from the constructor and from <c>with</c>.
/// </summary>
/// <remarks>
/// Interview angle: a record that cannot hold a bad value. Each checked property is declared again with an initializer
/// and an init accessor, because the constructor and <c>with</c> take different paths into the backing field. A row for
/// each path shows that neither one skips the check.
/// </remarks>
public class StageOutcomeTests
{
    // Special characters, built from their numbers so this file stays ASCII.
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Proves StageFailed keeps its error text exactly as given, leading and trailing white space included.
    [Fact]
    public void StageFailed_ErrorWithOuterWhiteSpace_KeepsItUnchanged()
    {
        string error = "  " + JobTestData.Error + " ";

        StageFailed failed = new(error);

        Assert.Equal(error, failed.Error);
    }

    // Proves a null error text throws exactly ArgumentNullException naming Error.
    [Fact]
    public void StageFailed_NullError_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("Error", () => new StageFailed(null!));
    }

    // Proves an empty error text, one space, and a tab with a carriage return and a line feed each throw exactly
    // ArgumentException naming Error.
    [Theory]
    [InlineData("Empty")]
    [InlineData("OneSpace")]
    [InlineData("TabCarriageReturnLineFeed")]
    public void StageFailed_BlankError_ThrowsArgumentException(string caseName)
    {
        string error = caseName switch
        {
            "Empty" => "",
            "OneSpace" => " ",
            "TabCarriageReturnLineFeed" => new string(new[] { Tab, CarriageReturn, LineFeed }),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Throws<ArgumentException>("Error", () => new StageFailed(error));
    }

    // Proves with, which never runs the property initializer, still refuses an empty error text through the init
    // accessor.
    [Fact]
    public void StageFailed_WithBlankError_ThrowsArgumentException()
    {
        StageFailed failed = new(JobTestData.Error);

        Assert.Throws<ArgumentException>("Error", () => failed with { Error = "" });
    }

    // Proves StageFlagged keeps each of the two reasons.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating)]
    [InlineData(OutOfScopeReason.RealPerson)]
    public void StageFlagged_EachReason_KeepsIt(OutOfScopeReason reason)
    {
        StageFlagged flagged = new(reason);

        Assert.Equal(reason, flagged.Reason);
    }

    // Proves a value outside the enum, just below and just above its two members, throws exactly
    // ArgumentOutOfRangeException naming Reason.
    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void StageFlagged_ValueOutsideEnum_ThrowsArgumentOutOfRange(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("Reason", () => new StageFlagged((OutOfScopeReason)value));
    }

    // Proves with, which never runs the property initializer, still refuses a value outside the enum through the init
    // accessor.
    [Fact]
    public void StageFlagged_WithValueOutsideEnum_ThrowsArgumentOutOfRange()
    {
        StageFlagged flagged = new(OutOfScopeReason.ContentRating);

        Assert.Throws<ArgumentOutOfRangeException>("Reason", () => flagged with { Reason = (OutOfScopeReason)2 });
    }
}
