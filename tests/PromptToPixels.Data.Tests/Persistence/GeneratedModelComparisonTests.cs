using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests GeneratedModelComparison: the difference lines for missing, extra, and changed files, their order, which text
/// changes count, and Normalize itself.
/// </summary>
/// <remarks>
/// Interview angle: a comparison that is strict about content and loose about the checkout. The drift test must fail on a
/// real change to a generated file, even a trailing space, but not because git or an editor changed the line endings or
/// added a byte order mark. Rows that should compare equal show what is made the same, rows that should differ show what
/// is kept. Every difference line holds a file name and a line number only, so the test log never shows generated text.
/// </remarks>
public class GeneratedModelComparisonTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char ByteOrderMark = (char)0xFEFF;

    // One file with the given name and text.
    private static GeneratedFile Named(string name, string text)
    {
        return new GeneratedFile(name, text);
    }

    // Five lines joined with line feeds, with the given text as line 3.
    private static string FiveLines(string third)
    {
        return string.Join(LineFeed, "one", "two", third, "four", "five");
    }

    // Proves two equal lists of two files give no difference.
    [Fact]
    public void Compare_EqualLists_NoDifference()
    {
        GeneratedFile[] expected = [Named("A.cs", "a"), Named("B.cs", "b")];
        GeneratedFile[] actual = [Named("A.cs", "a"), Named("B.cs", "b")];

        Assert.Empty(GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves two empty lists give no difference.
    [Fact]
    public void Compare_EmptyLists_NoDifference()
    {
        Assert.Empty(GeneratedModelComparison.Compare([], []));
    }

    // Proves a file only in the expected list is reported as missing.
    [Fact]
    public void Compare_OnlyInExpected_ReportsMissing()
    {
        GeneratedFile[] expected = [Named("A.cs", "a"), Named("B.cs", "b")];
        GeneratedFile[] actual = [Named("A.cs", "a")];

        string[] lines = ["Missing: B.cs"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves a file only in the actual list is reported as extra.
    [Fact]
    public void Compare_OnlyInActual_ReportsExtra()
    {
        GeneratedFile[] expected = [Named("A.cs", "a")];
        GeneratedFile[] actual = [Named("A.cs", "a"), Named("C.cs", "c")];

        string[] lines = ["Extra: C.cs"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves a text that differs in line 3 of 5 is reported as changed at line 3.
    [Fact]
    public void Compare_LineThreeDiffers_ReportsLine3()
    {
        GeneratedFile[] expected = [Named("A.cs", FiveLines("three"))];
        GeneratedFile[] actual = [Named("A.cs", FiveLines("THREE"))];

        string[] lines = ["Changed: A.cs, first difference at line 3"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves that when one text has a line the other does not, that line is the first difference, whichever side has
    // it: three lines against two give line 3.
    [Theory]
    [InlineData("ExpectedLonger")]
    [InlineData("ActualLonger")]
    public void Compare_OneTextHasExtraLine_ReportsThatLine(string caseName)
    {
        string longer = "a" + LineFeed + "b" + LineFeed + "c";
        string shorter = "a" + LineFeed + "b";
        (string expectedText, string actualText) = caseName switch
        {
            "ExpectedLonger" => (longer, shorter),
            "ActualLonger" => (shorter, longer),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        IReadOnlyList<string> differences = GeneratedModelComparison.Compare([Named("A.cs", expectedText)], [Named("A.cs", actualText)]);

        string[] lines = ["Changed: A.cs, first difference at line 3"];
        Assert.Equal(lines, differences);
    }

    // Proves texts that differ only in line endings give no difference: a carriage return and line feed, a lone carriage
    // return, a carriage return at the very end, a carriage return and line feed at the very end, and a text that mixes
    // all three, each against the same text with line feeds.
    [Theory]
    [InlineData("CarriageReturnLineFeed")]
    [InlineData("LoneCarriageReturn")]
    [InlineData("EndsInCarriageReturn")]
    [InlineData("EndsInCarriageReturnLineFeed")]
    [InlineData("Mixed")]
    public void Compare_OnlyLineEndingsDiffer_NoDifference(string caseName)
    {
        string crlf = new([CarriageReturn, LineFeed]);
        (string other, string withLineFeeds) = caseName switch
        {
            "CarriageReturnLineFeed" => ("a" + crlf + "b", "a" + LineFeed + "b"),
            "LoneCarriageReturn" => ("a" + CarriageReturn + "b", "a" + LineFeed + "b"),
            "EndsInCarriageReturn" => ("a" + CarriageReturn, "a" + LineFeed),
            "EndsInCarriageReturnLineFeed" => ("a" + crlf, "a" + LineFeed),
            "Mixed" => (
                "a" + crlf + "b" + CarriageReturn + "c" + LineFeed + "d",
                "a" + LineFeed + "b" + LineFeed + "c" + LineFeed + "d"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Empty(GeneratedModelComparison.Compare([Named("A.cs", other)], [Named("A.cs", withLineFeeds)]));
    }

    // Proves a byte order mark at the very start of one side gives no difference, on either side.
    [Theory]
    [InlineData("OnExpected")]
    [InlineData("OnActual")]
    public void Compare_LeadingByteOrderMark_NoDifference(string caseName)
    {
        string plain = "a" + LineFeed + "b";
        string marked = ByteOrderMark + plain;
        (string expectedText, string actualText) = caseName switch
        {
            "OnExpected" => (marked, plain),
            "OnActual" => (plain, marked),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Empty(GeneratedModelComparison.Compare([Named("A.cs", expectedText)], [Named("A.cs", actualText)]));
    }

    // Proves a byte order mark in the middle of a line is a difference: only a leading one is removed.
    [Fact]
    public void Compare_ByteOrderMarkInsideLine_ReportsChanged()
    {
        GeneratedFile[] expected = [Named("A.cs", "ab")];
        GeneratedFile[] actual = [Named("A.cs", "a" + ByteOrderMark + "b")];

        string[] lines = ["Changed: A.cs, first difference at line 1"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves a trailing space on a line is a difference at that line, and so is a missing final line ending, at the
    // empty line after it.
    [Theory]
    [InlineData("TrailingSpace", "Changed: A.cs, first difference at line 1")]
    [InlineData("MissingFinalLineEnding", "Changed: A.cs, first difference at line 2")]
    public void Compare_TrailingSpaceOrMissingFinalLineEnding_ReportsChanged(string caseName, string expectedLine)
    {
        (string expectedText, string actualText) = caseName switch
        {
            "TrailingSpace" => ("a" + LineFeed, "a " + LineFeed),
            "MissingFinalLineEnding" => ("a" + LineFeed, "a"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        IReadOnlyList<string> differences = GeneratedModelComparison.Compare([Named("A.cs", expectedText)], [Named("A.cs", actualText)]);

        string[] lines = [expectedLine];
        Assert.Equal(lines, differences);
    }

    // Proves three differences at once come back sorted by file name, whatever their kind.
    [Fact]
    public void Compare_ThreeDifferences_SortedByName()
    {
        GeneratedFile[] expected = [Named("Z.cs", "z"), Named("M.cs", "m")];
        GeneratedFile[] actual = [Named("M.cs", "changed"), Named("A.cs", "a")];

        string[] lines = ["Extra: A.cs", "Changed: M.cs, first difference at line 1", "Missing: Z.cs"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves names that differ only in case are different names: the expected one is missing and the actual one is extra,
    // in ordinal order.
    [Fact]
    public void Compare_NamesDifferOnlyInCase_MissingThenExtra()
    {
        GeneratedFile[] expected = [Named("Job.cs", "a")];
        GeneratedFile[] actual = [Named("job.cs", "a")];

        string[] lines = ["Missing: Job.cs", "Extra: job.cs"];
        Assert.Equal(lines, GeneratedModelComparison.Compare(expected, actual));
    }

    // Proves a null expected list is refused with ArgumentNullException naming it.
    [Fact]
    public void Compare_NullExpected_Throws()
    {
        Assert.Throws<ArgumentNullException>("expected", () => GeneratedModelComparison.Compare(null!, []));
    }

    // Proves a null actual list is refused with ArgumentNullException naming it.
    [Fact]
    public void Compare_NullActual_Throws()
    {
        Assert.Throws<ArgumentNullException>("actual", () => GeneratedModelComparison.Compare([], null!));
    }

    // Proves Normalize removes a leading byte order mark and turns a carriage return and line feed pair, and a lone
    // carriage return, into line feeds, keeping a line feed as it is.
    [Fact]
    public void Normalize_MixedText_GivesLineFeeds()
    {
        string text = new([ByteOrderMark, 'a', CarriageReturn, LineFeed, 'b', CarriageReturn, 'c', LineFeed]);

        string expected = new(['a', LineFeed, 'b', LineFeed, 'c', LineFeed]);
        Assert.Equal(expected, GeneratedModelComparison.Normalize(text));
    }

    // Proves Normalize removes only the first of two leading byte order marks.
    [Fact]
    public void Normalize_TwoByteOrderMarks_RemovesFirstOnly()
    {
        string text = new([ByteOrderMark, ByteOrderMark, 'a']);

        string expected = new([ByteOrderMark, 'a']);
        Assert.Equal(expected, GeneratedModelComparison.Normalize(text));
    }
}
