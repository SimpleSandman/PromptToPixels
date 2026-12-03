using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests SchemaScriptName: the exact shape IsValid accepts, and the number NumberOf reads from a valid name.
/// </summary>
/// <remarks>
/// Interview angle: an allow-list check tested from both sides. The number in a script's name decides the order in which
/// the schema is built, so the check accepts one exact shape. The refused rows are near misses by one character: a digit
/// too few or too many, a hyphen out of place, the wrong case, padding, a folder, and characters outside ASCII that
/// look like digits or letters.
/// </remarks>
public class SchemaScriptNameTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char ArabicIndicDigitOne = (char)0x0661;
    private const char LetterEWithAcute = (char)0x00E9;

    // Proves IsValid accepts names of the exact shape: one word or several, words with digits, the highest number, and
    // the number zero, which the name rule allows and the list rule refuses.
    [Theory]
    [InlineData("0001-a.sql")]
    [InlineData("0001-create-schema-journal.sql")]
    [InlineData("0002-create-job-tables.sql")]
    [InlineData("0010-add-2-columns.sql")]
    [InlineData("9999-z9.sql")]
    [InlineData("0000-a.sql")]
    public void IsValid_ExactShape_ReturnsTrue(string name)
    {
        Assert.True(SchemaScriptName.IsValid(name));
    }

    // Proves IsValid refuses everything else: null and empty text, no word, too few or too many digits, a letter in the
    // number, an underscore, upper case in a word or the extension, another or no extension, two hyphens in a row, a
    // hyphen before the extension, a dot or a space inside, padding on either side, and a folder in front.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0001.sql")]
    [InlineData("0001-.sql")]
    [InlineData("001-a.sql")]
    [InlineData("00001-a.sql")]
    [InlineData("a001-a.sql")]
    [InlineData("0001_a.sql")]
    [InlineData("0001-a_b.sql")]
    [InlineData("0001-A.sql")]
    [InlineData("0001-a.SQL")]
    [InlineData("0001-a.txt")]
    [InlineData("0001-a")]
    [InlineData("0001-a--b.sql")]
    [InlineData("0001-a-.sql")]
    [InlineData("0001-a.b.sql")]
    [InlineData("0001-a b.sql")]
    [InlineData(" 0001-a.sql")]
    [InlineData("0001-a.sql ")]
    [InlineData("Scripts/0001-a.sql")]
    public void IsValid_OtherText_ReturnsFalse(string? name)
    {
        Assert.False(SchemaScriptName.IsValid(name));
    }

    // Proves IsValid refuses a valid name with a line feed after it, a digit from another script in the number, and a
    // letter outside a to z in a word, so the check compares characters by range and does not trim.
    [Theory]
    [InlineData("TrailingLineFeed")]
    [InlineData("ArabicIndicDigit")]
    [InlineData("LetterOutsideAscii")]
    public void IsValid_CharacterBuiltInTest_ReturnsFalse(string caseName)
    {
        string name = caseName switch
        {
            "TrailingLineFeed" => "0001-a.sql" + LineFeed,
            "ArabicIndicDigit" => ArabicIndicDigitOne + "001-a.sql",
            "LetterOutsideAscii" => "0001-" + LetterEWithAcute + ".sql",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.False(SchemaScriptName.IsValid(name));
    }

    // Proves NumberOf reads the four digits as a decimal number, with leading zeros, the highest number, and zero.
    [Theory]
    [InlineData("0001-a.sql", 1)]
    [InlineData("0042-x.sql", 42)]
    [InlineData("9999-z9.sql", 9999)]
    [InlineData("0000-a.sql", 0)]
    public void NumberOf_ValidName_ReturnsNumber(string name, int expected)
    {
        Assert.Equal(expected, SchemaScriptName.NumberOf(name));
    }

    // Proves NumberOf refuses a name that is not valid with exactly ArgumentException naming the parameter name.
    [Fact]
    public void NumberOf_InvalidName_ThrowsArgumentExceptionNamingName()
    {
        Assert.Throws<ArgumentException>("name", () => SchemaScriptName.NumberOf("0001-A.sql"));
    }
}
