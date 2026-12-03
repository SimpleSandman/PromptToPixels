using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Tests SchemaScriptHash.Compute: which changes to a text give the same hash, and which do not.</summary>
/// <remarks>
/// Interview angle: deciding what counts as the same file. A script is frozen once applied, and the journal compares
/// hashes, so a checkout with other line endings must hash alike and a real edit must not. Rows that share a literal
/// show which forms are made the same: both line endings, a lone carriage return even at the very end, and a byte order
/// mark at the start. Rows with literals of their own show what is kept: a trailing space, a trailing line feed, and a
/// byte order mark inside the text. One row pins the UTF-8 encoding.
/// </remarks>
public class SchemaScriptHashTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char ByteOrderMark = (char)0xFEFF;
    private const char LetterEWithAcute = (char)0x00E9;

    // Proves Compute returns the listed hash for each text. The two-line rows share one literal, two carriage returns
    // and a line feed hash like two line feeds, a leading byte order mark hashes like no mark, and a trailing carriage
    // return hashes like a trailing line feed, which also shows that the last character reads nothing past the text.
    [Theory]
    [InlineData("Abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("Empty", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("TwoLinesLineFeed", "7e18f737311b2dc3b2f269dd78396b0351f14fb66efa879f768cb23181883c78")]
    [InlineData("TwoLinesCarriageReturnLineFeed", "7e18f737311b2dc3b2f269dd78396b0351f14fb66efa879f768cb23181883c78")]
    [InlineData("TwoLinesCarriageReturn", "7e18f737311b2dc3b2f269dd78396b0351f14fb66efa879f768cb23181883c78")]
    [InlineData("CarriageReturnTwiceThenLineFeed", "38022fd2b8dbc5cb3d2cee74e083edbf59e3d4e13d067ebcb5db633d4cff4d8c")]
    [InlineData("TwoLineFeeds", "38022fd2b8dbc5cb3d2cee74e083edbf59e3d4e13d067ebcb5db633d4cff4d8c")]
    [InlineData("LeadingByteOrderMark", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("ByteOrderMarkInside", "bfb5219900fde1274f0b8dfe52ca9ae6dbc04b6d5e81fde2a5b421e5363cf11b")]
    [InlineData("TrailingSpace", "5488613c42b0d34d60f7aa9e94be317a3ee102a2bbd91ccc73cc79fbc2269955")]
    [InlineData("TrailingLineFeed", "edeaaff3f1774ad2888673770c6d64097e391bc362d7d6fb34982ddf0efd18cb")]
    [InlineData("TrailingCarriageReturn", "edeaaff3f1774ad2888673770c6d64097e391bc362d7d6fb34982ddf0efd18cb")]
    [InlineData("LetterOutsideAscii", "4a99557e4033c3539de2eb65472017cad5f9557f7a0625a09f1c3f6e2ba69c4c")]
    public void Compute_Text_ReturnsListedHash(string caseName, string expected)
    {
        string text = caseName switch
        {
            "Abc" => "abc",
            "Empty" => "",
            "TwoLinesLineFeed" => "a" + LineFeed + "b",
            "TwoLinesCarriageReturnLineFeed" => "a" + CarriageReturn + LineFeed + "b",
            "TwoLinesCarriageReturn" => "a" + CarriageReturn + "b",
            "CarriageReturnTwiceThenLineFeed" => "a" + CarriageReturn + CarriageReturn + LineFeed + "b",
            "TwoLineFeeds" => "a" + LineFeed + LineFeed + "b",
            "LeadingByteOrderMark" => ByteOrderMark + "abc",
            "ByteOrderMarkInside" => "a" + ByteOrderMark + "bc",
            "TrailingSpace" => "abc ",
            "TrailingLineFeed" => "abc" + LineFeed,
            "TrailingCarriageReturn" => "abc" + CarriageReturn,
            "LetterOutsideAscii" => new string(LetterEWithAcute, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, SchemaScriptHash.Compute(text));
    }

    // Proves a null text is refused with ArgumentNullException naming it.
    [Fact]
    public void Compute_NullText_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("text", () => SchemaScriptHash.Compute(null!));
    }
}
