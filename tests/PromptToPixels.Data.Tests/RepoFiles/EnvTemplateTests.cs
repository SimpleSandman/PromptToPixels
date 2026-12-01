using Xunit;

namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// Tests EnvTemplate.Parse, the helper that reads the lines of an env template such as .env.example.
/// </summary>
/// <remarks>
/// Interview angle: pinning a tiny file format before trusting checks built on it. Each row is one line rule: what is
/// skipped, how a name and a value are cut and trimmed, how both line endings read the same, and what counts as
/// malformed. Every test compares both whole lists, so a line that lands in the wrong list fails as surely as a wrong
/// value.
/// </remarks>
public class EnvTemplateTests
{
    // Line break characters, built from their numbers so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Proves an empty text gives no entry and no malformed line.
    [Fact]
    public void Parse_EmptyText_GivesNothing()
    {
        EnvTemplate template = EnvTemplate.Parse("");

        Assert.Empty(template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves a comment line, an empty line, a line of spaces, and an indented comment are all skipped.
    [Fact]
    public void Parse_CommentEmptyAndBlankLines_AreSkipped()
    {
        string text = string.Join(LineFeed, "# c", "", "   ", "  # indented");

        EnvTemplate template = EnvTemplate.Parse(text);

        Assert.Empty(template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves a name with nothing after the equals sign gives an entry with an empty value.
    [Fact]
    public void Parse_NameWithEmptyValue_GivesEntryWithEmptyValue()
    {
        EnvTemplate template = EnvTemplate.Parse("A=");

        EnvEntry[] expected = [new EnvEntry("A", "")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves a name with a value gives an entry with both.
    [Fact]
    public void Parse_NameWithValue_GivesEntry()
    {
        EnvTemplate template = EnvTemplate.Parse("A=value");

        EnvEntry[] expected = [new EnvEntry("A", "value")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves spaces before the name, around the equals sign, and after the value are removed.
    [Fact]
    public void Parse_SpacesAroundNameAndValue_AreRemoved()
    {
        EnvTemplate template = EnvTemplate.Parse(" A = value ");

        EnvEntry[] expected = [new EnvEntry("A", "value")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves only the first equals sign separates the name from the value, so the value keeps the second one.
    [Fact]
    public void Parse_SecondEqualsSign_BelongsToValue()
    {
        EnvTemplate template = EnvTemplate.Parse("A=b=c");

        EnvEntry[] expected = [new EnvEntry("A", "b=c")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves lines that end with a carriage return and a line feed read like lines that end with a line feed alone, so
    // a checkout with either line ending gives the same entries.
    [Fact]
    public void Parse_CarriageReturnLineFeedEndings_ReadLikeOthers()
    {
        string text = "A=" + CarriageReturn + LineFeed + "B=x" + CarriageReturn + LineFeed;

        EnvTemplate template = EnvTemplate.Parse(text);

        EnvEntry[] expected = [new EnvEntry("A", ""), new EnvEntry("B", "x")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }

    // Proves a line with no equals sign, with no name, with a name that starts with a digit, or with a space inside the
    // name is malformed, and is reported as it stands.
    [Theory]
    [InlineData("A")]
    [InlineData("=x")]
    [InlineData("1A=x")]
    [InlineData("A B=x")]
    public void Parse_LineWithoutVariableName_IsMalformed(string line)
    {
        EnvTemplate template = EnvTemplate.Parse(line);

        Assert.Empty(template.Entries);
        string[] expected = [line];
        Assert.Equal(expected, template.MalformedLines);
    }

    // Proves a name that appears twice gives two entries, in order, so a check for duplicates can see both.
    [Fact]
    public void Parse_NameTwice_GivesTwoEntriesInOrder()
    {
        string text = string.Join(LineFeed, "A=", "A=");

        EnvTemplate template = EnvTemplate.Parse(text);

        EnvEntry[] expected = [new EnvEntry("A", ""), new EnvEntry("A", "")];
        Assert.Equal(expected, template.Entries);
        Assert.Empty(template.MalformedLines);
    }
}
