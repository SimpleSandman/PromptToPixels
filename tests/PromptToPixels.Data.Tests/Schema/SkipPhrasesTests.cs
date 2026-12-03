using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Tests SkipPhrases.Find, the helper that looks for IF NOT EXISTS and IF EXISTS in a script's text.</summary>
/// <remarks>
/// Interview angle: testing the test helper before trusting the check built on it. The rows cover both phrases, lower
/// case, runs of spaces, a line feed and a tab between the words, a phrase in a comment, which counts and is a known
/// limit, a text with neither, and a text with both, which pins the order of the result.
/// </remarks>
public class SkipPhrasesTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;

    // Proves Find returns exactly the listed phrases for each text, in the order IF NOT EXISTS, IF EXISTS.
    [Theory]
    [InlineData("PlainCreate")]
    [InlineData("CreateIfNotExists")]
    [InlineData("DropIfExists")]
    [InlineData("LowerCase")]
    [InlineData("ThreeSpaces")]
    [InlineData("LineFeedBetweenWords")]
    [InlineData("TabBetweenWords")]
    [InlineData("CommentLine")]
    [InlineData("CreateOrReplaceView")]
    [InlineData("BothPhrases")]
    public void Find_Text_ReturnsListedPhrases(string caseName)
    {
        (string text, string[] expected) = caseName switch
        {
            "PlainCreate" => ("CREATE TABLE t (id integer);", Array.Empty<string>()),
            "CreateIfNotExists" => ("CREATE TABLE IF NOT EXISTS t (id integer);", new[] { "IF NOT EXISTS" }),
            "DropIfExists" => ("DROP TABLE IF EXISTS t;", new[] { "IF EXISTS" }),
            "LowerCase" => ("create table if not exists t (id integer);", new[] { "IF NOT EXISTS" }),
            "ThreeSpaces" => ("drop table if   exists t;", new[] { "IF EXISTS" }),
            "LineFeedBetweenWords" => (
                "CREATE TABLE IF NOT" + LineFeed + "EXISTS t (id integer);",
                new[] { "IF NOT EXISTS" }),
            "TabBetweenWords" => ("DROP TABLE IF" + Tab + "EXISTS t;", new[] { "IF EXISTS" }),
            "CommentLine" => ("-- IF EXISTS", new[] { "IF EXISTS" }),
            "CreateOrReplaceView" => ("CREATE OR REPLACE VIEW v AS SELECT 1;", Array.Empty<string>()),
            "BothPhrases" => (
                "DROP TABLE IF EXISTS a; CREATE TABLE IF NOT EXISTS b (id integer);",
                new[] { "IF NOT EXISTS", "IF EXISTS" }),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, SkipPhrases.Find(text));
    }
}
