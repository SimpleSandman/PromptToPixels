using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Processing;

/// <summary>
/// Tests StageErrorText.Clean: null and blank texts give the fixed text, the character with code zero becomes a question
/// mark, a long text is cut to 1,000 characters without splitting a surrogate pair, and a text that is blank after the
/// cut gives the fixed text.
/// </summary>
/// <remarks>
/// Interview angle: cleaning untrusted text at the edge of the store. Each step is tested on both sides of its boundary,
/// 1,000 and 1,001 characters, and a pair that ends exactly at the cut against one that crosses it. Every expected text
/// is written out or built from literal counts, so a wrong limit cannot pass by checking itself.
/// </remarks>
public class StageErrorTextTests
{
    // The fixed text for a missing error, written as a literal so the test does not read it from the code under test.
    private const string ExpectedNoText = "The stage failed and gave no error text.";

    // Special characters, built from their numbers so this file stays ASCII.
    private const char Nul = (char)0;
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char HighSurrogate = (char)0xD83D;
    private const char LowSurrogate = (char)0xDE00;

    // Proves null gives the fixed text.
    [Fact]
    public void Clean_Null_GivesNoText()
    {
        Assert.Equal(ExpectedNoText, StageErrorText.Clean(null));
    }

    // Proves an empty text, one space, and a tab with a carriage return and a line feed each give the fixed text.
    [Theory]
    [InlineData("Empty")]
    [InlineData("OneSpace")]
    [InlineData("TabCarriageReturnLineFeed")]
    public void Clean_BlankText_GivesNoText(string caseName)
    {
        string text = caseName switch
        {
            "Empty" => "",
            "OneSpace" => " ",
            "TabCarriageReturnLineFeed" => new string(new[] { Tab, CarriageReturn, LineFeed }),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(ExpectedNoText, StageErrorText.Clean(text));
    }

    // Proves an ordinary text comes back unchanged, its leading and trailing white space included: nothing is trimmed.
    [Fact]
    public void Clean_OrdinaryText_ComesBackUnchanged()
    {
        string text = "  " + JobTestData.Error + " ";

        Assert.Equal(text, StageErrorText.Clean(text));
    }

    // Proves a text of exactly 1,000 characters is not cut.
    [Fact]
    public void Clean_ExactlyMaxLength_ComesBackUnchanged()
    {
        string text = new('a', 1000);

        Assert.Equal(text, StageErrorText.Clean(text));
    }

    // Proves a text of 1,001 characters comes back as its first 1,000.
    [Fact]
    public void Clean_OneOverMaxLength_KeepsFirstThousand()
    {
        Assert.Equal(new string('a', 1000), StageErrorText.Clean(new string('a', 1001)));
    }

    // Proves a surrogate pair whose first half is at index 999 is dropped whole: 999 letters, a pair, and a letter give
    // the 999 letters, so the result never ends with half of a pair.
    [Fact]
    public void Clean_PairAcrossTheCut_DropsThePairWhole()
    {
        string text = new string('a', 999) + new string(new[] { HighSurrogate, LowSurrogate }) + "b";

        Assert.Equal(new string('a', 999), StageErrorText.Clean(text));
    }

    // Proves a surrogate pair whose second half is at index 999 is kept: 998 letters, a pair, and five more letters give
    // the first 1,000 characters, which end with the whole pair.
    [Fact]
    public void Clean_PairEndingAtTheCut_KeepsThePair()
    {
        string pair = new(new[] { HighSurrogate, LowSurrogate });
        string text = new string('a', 998) + pair + new string('b', 5);

        Assert.Equal(new string('a', 998) + pair, StageErrorText.Clean(text));
    }

    // Proves each character with code zero becomes a question mark and no other character changes: one inside a text,
    // several at both ends, and a text of nothing else, which is not blank afterwards.
    [Theory]
    [InlineData("OneInside", "a?b")]
    [InlineData("SeveralAtTheEnds", "?a??")]
    [InlineData("OnlyNul", "???")]
    public void Clean_NullCharacters_BecomeQuestionMarks(string caseName, string expected)
    {
        string text = caseName switch
        {
            "OneInside" => "a" + Nul + "b",
            "SeveralAtTheEnds" => Nul + "a" + Nul + Nul,
            "OnlyNul" => new string(Nul, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, StageErrorText.Clean(text));
    }

    // Proves the blank check runs after the cut: 1,000 spaces and a letter are not blank, but their first 1,000
    // characters are, so the result is the fixed text.
    [Fact]
    public void Clean_LongTextBlankBeforeTheCut_GivesNoText()
    {
        Assert.Equal(ExpectedNoText, StageErrorText.Clean(new string(' ', 1000) + "x"));
    }

    // Proves the limit is 1,000 and the fixed text is the sentence above, both written as literals.
    [Theory]
    [InlineData("MaxLength")]
    [InlineData("NoText")]
    public void Constants_HaveFixedValues(string caseName)
    {
        switch (caseName)
        {
            case "MaxLength":
                int maxLength = StageErrorText.MaxLength;
                Assert.Equal(1000, maxLength);
                break;
            case "NoText":
                string noText = StageErrorText.NoText;
                Assert.Equal(ExpectedNoText, noText);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case.");
        }
    }
}
