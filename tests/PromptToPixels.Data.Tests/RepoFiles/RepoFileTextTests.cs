using Xunit;

namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>Tests RepoFileText.CodeLines, the helper that picks the code lines of a repository file.</summary>
/// <remarks>
/// Interview angle: pinning a helper that other checks trust. The tests of compose.yaml look for whole lines among the
/// code lines, so a comment that slipped in, or an indented line that kept its spaces, would make those checks pass or
/// fail for the wrong reason. Each test joins its lines with a line feed and compares the whole returned list, in order.
/// </remarks>
public class RepoFileTextTests
{
    // The line feed, built from its number so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;

    // Proves a comment line is left out and the line after it is kept.
    [Fact]
    public void CodeLines_CommentLine_IsLeftOut()
    {
        string text = string.Join(LineFeed, "# a comment", "name: value");

        string[] expected = ["name: value"];
        Assert.Equal(expected, RepoFileText.CodeLines(text));
    }

    // Proves an empty line is left out and the lines around it are kept, in order.
    [Fact]
    public void CodeLines_EmptyLine_IsLeftOut()
    {
        string text = string.Join(LineFeed, "first", "", "second");

        string[] expected = ["first", "second"];
        Assert.Equal(expected, RepoFileText.CodeLines(text));
    }

    // Proves a line indented by four spaces comes back trimmed.
    [Fact]
    public void CodeLines_IndentedLine_IsTrimmed()
    {
        string text = string.Join(LineFeed, "    image: postgres");

        string[] expected = ["image: postgres"];
        Assert.Equal(expected, RepoFileText.CodeLines(text));
    }

    // Proves a comment line indented by two spaces is left out, because the hash sign is looked for after trimming.
    [Fact]
    public void CodeLines_IndentedCommentLine_IsLeftOut()
    {
        string text = string.Join(LineFeed, "  # indented", "kept");

        string[] expected = ["kept"];
        Assert.Equal(expected, RepoFileText.CodeLines(text));
    }

    // Proves a line with a hash sign after other text is kept whole, so only a line that starts with one is a comment.
    [Fact]
    public void CodeLines_HashAfterText_IsKeptWhole()
    {
        string text = string.Join(LineFeed, "value # not a comment");

        string[] expected = ["value # not a comment"];
        Assert.Equal(expected, RepoFileText.CodeLines(text));
    }
}
