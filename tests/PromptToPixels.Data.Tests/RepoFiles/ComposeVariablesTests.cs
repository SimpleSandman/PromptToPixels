using Xunit;

namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// Tests ComposeVariables.Find, the helper that lists the variable references in a Compose file's text.
/// </summary>
/// <remarks>
/// Interview angle: a test helper earns its own tests. The checks of compose.yaml are only as good as the reader they
/// use, so every reference form Compose documents is a row here: a plain reference, each operator after a name, a
/// reference nested in a default value, the escaped dollar sign, a reference without braces, names that repeat, and
/// truncated or malformed text that must neither be read as a name nor read past the end.
/// </remarks>
public class ComposeVariablesTests
{
    // Proves each text gives exactly the listed names, in order and each once, in each of the two lists.
    [Theory]
    [InlineData("image: postgres", new string[0], new string[0])]
    [InlineData("${A}", new[] { "A" }, new string[0])]
    [InlineData("${A:?needed}", new[] { "A" }, new string[0])]
    [InlineData("${A?needed}", new[] { "A" }, new string[0])]
    [InlineData("${A:-x}", new[] { "A" }, new string[0])]
    [InlineData("${A-x}", new[] { "A" }, new string[0])]
    [InlineData("${A:+x}", new[] { "A" }, new string[0])]
    [InlineData("${A:-${B}}", new[] { "A", "B" }, new string[0])]
    [InlineData("$$A", new string[0], new string[0])]
    [InlineData("$${A}", new string[0], new string[0])]
    [InlineData("$A", new string[0], new[] { "A" })]
    [InlineData("$$$A", new string[0], new[] { "A" })]
    [InlineData("x ${A_1} y ${b2}", new[] { "A_1", "b2" }, new string[0])]
    [InlineData("${A} ${A}", new[] { "A" }, new string[0])]
    [InlineData("$", new string[0], new string[0])]
    [InlineData("${", new string[0], new string[0])]
    [InlineData("$1", new string[0], new string[0])]
    [InlineData("${1A}", new string[0], new string[0])]
    [InlineData("${A", new[] { "A" }, new string[0])]
    [InlineData("${A}$B", new[] { "A" }, new[] { "B" })]
    public void Find_Text_GivesListedNamesInOrder(string text, string[] braced, string[] unbraced)
    {
        ComposeVariables found = ComposeVariables.Find(text);

        Assert.Equal(braced, found.Braced);
        Assert.Equal(unbraced, found.Unbraced);
    }
}
