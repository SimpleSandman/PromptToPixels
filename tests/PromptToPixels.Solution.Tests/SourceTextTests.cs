using Xunit;

namespace PromptToPixels.Solution.Tests;

/// <summary>
/// Tests SourceText on lines and texts built here: which line is a comment line, and which numbers the accepted lines of
/// a text get.
/// </summary>
/// <remarks>
/// Interview angle: testing the ground that several guards stand on. The guards skip comment lines and report line
/// numbers, and all of them get both from here. A wrong rule for comments would hide a finding or report a harmless
/// sentence, and a wrong number would send the reader to the wrong line, so both rules are pinned before any guard
/// uses them.
/// </remarks>
public class SourceTextTests
{
    // Special characters, built from their numbers so that no escape sequence is typed into this file.
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Proves a line is a comment line exactly when two slashes come first after spaces and tabs: at the very start, after
    // four spaces in a documentation comment, and after a tab. Code with a comment at its end and an empty line are not.
    [Theory]
    [InlineData("SlashesFirst", true)]
    [InlineData("DocumentationCommentAfterSpaces", true)]
    [InlineData("SlashesAfterTab", true)]
    [InlineData("CodeWithCommentAtItsEnd", false)]
    [InlineData("EmptyLine", false)]
    public void IsCommentLine_Line_IsTrueOnlyForALineThatStartsWithTwoSlashes(string caseName, bool expected)
    {
        string line = caseName switch
        {
            "SlashesFirst" => "// x",
            "DocumentationCommentAfterSpaces" => "    /// x",
            "SlashesAfterTab" => Tab + "// x",
            "CodeWithCommentAtItsEnd" => "int count = 1; // x",
            "EmptyLine" => string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, SourceText.IsCommentLine(line));
    }

    // Proves the numbers start at 1 and count every line, an empty one too: in a text with carriage return and line feed
    // endings, the accepted lines 2 and 4 give 2 and 4, in that order. The rule accepts a line only with its carriage
    // return still at the end, so the test also shows that the cut leaves it there.
    [Fact]
    public void LineNumbers_TextWithCarriageReturns_CountsEveryLineFromOne()
    {
        string accepted = "pick" + CarriageReturn;
        string text = "first" + CarriageReturn + LineFeed
            + accepted + LineFeed
            + CarriageReturn + LineFeed
            + accepted + LineFeed
            + "last";

        int[] expected = [2, 4];
        Assert.Equal(expected, SourceText.LineNumbers(text, line => string.Equals(line, accepted, StringComparison.Ordinal)));
    }
}
