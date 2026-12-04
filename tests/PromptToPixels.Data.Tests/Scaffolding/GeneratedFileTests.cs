using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests GeneratedFile: which names are refused, that a null text is refused and an empty one is not, and that both
/// values come back unchanged.
/// </summary>
/// <remarks>
/// Interview angle: a value type that keeps a path out of a name. The name is later joined to a folder, so a name with a
/// separator or a folder step could write outside that folder. The type refuses such a name when it is made, on every
/// operating system alike, so no later code has to check it again.
/// </remarks>
public class GeneratedFileTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Proves a null name is refused with ArgumentNullException naming it.
    [Fact]
    public void Constructor_NullName_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("name", () => new GeneratedFile(null!, "text"));
    }

    // Proves an empty name, and one of a single space, are refused with exactly ArgumentException naming it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_EmptyOrBlankName_ThrowsArgumentException(string name)
    {
        Assert.Throws<ArgumentException>("name", () => new GeneratedFile(name, "text"));
    }

    // Proves a name that holds a slash or a backslash, or that is a folder step, is refused with exactly
    // ArgumentException naming it. The test runs the same on every operating system.
    [Theory]
    [InlineData("a/b.cs")]
    [InlineData("a\\b.cs")]
    [InlineData(".")]
    [InlineData("..")]
    public void Constructor_NameWithSeparatorOrDots_ThrowsArgumentException(string name)
    {
        Assert.Throws<ArgumentException>("name", () => new GeneratedFile(name, "text"));
    }

    // Proves a null text is refused with ArgumentNullException naming it.
    [Fact]
    public void Constructor_NullText_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("text", () => new GeneratedFile("Job.cs", null!));
    }

    // Proves an empty text is accepted and kept.
    [Fact]
    public void Constructor_EmptyText_IsAccepted()
    {
        GeneratedFile file = new("Empty.cs", "");

        Assert.Equal("", file.Text);
    }

    // Proves the name and the text come back exactly as given, for a text with a carriage return and line feed pair, so
    // the type changes no line ending.
    [Fact]
    public void Properties_NameAndText_ComeBackUnchanged()
    {
        string text = "a" + CarriageReturn + LineFeed + "b";

        GeneratedFile file = new("Job.cs", text);

        Assert.Equal("Job.cs", file.Name);
        Assert.Equal(text, file.Text);
    }
}
