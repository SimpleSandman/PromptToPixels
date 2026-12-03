using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests the schema scripts as the Data assembly embeds them: their names, that the list rules pass, their characters,
/// that they hold no skip phrase, and their pinned hashes.
/// </summary>
/// <remarks>
/// Interview angle: freezing what has shipped. A merged schema script is never edited, so each one's hash is pinned as a
/// literal here, and a changed character fails this class before it reaches a database. The other tests guard
/// what a new script must keep: a name the list accepts, plain ASCII text, and no phrase that would let a statement skip.
/// </remarks>
public class EmbeddedSchemaScriptsTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Proves the assembly embeds exactly the two scripts, under their file names, and Load returns them in name order.
    [Fact]
    public void Load_Called_ReturnsTwoScriptsInNameOrder()
    {
        string[] expected = ["0001-create-schema-journal.sql", "0002-create-job-tables.sql"];

        Assert.Equal(expected, EmbeddedSchemaScripts.Load().Select(script => script.Name));
    }

    // Proves the embedded scripts pass every list rule and keep their names and order.
    [Fact]
    public void Order_EmbeddedScripts_PassesAndKeepsNames()
    {
        string[] expected = ["0001-create-schema-journal.sql", "0002-create-job-tables.sql"];

        IReadOnlyList<SchemaScript> ordered = SchemaScriptList.Order(EmbeddedSchemaScripts.Load());

        Assert.Equal(expected, ordered.Select(script => script.Name));
    }

    // Proves every character of every embedded script is a line feed, a carriage return, or a character from the space
    // to the tilde. A failure lists each script and position that breaks the rule.
    [Fact]
    public void Load_EveryCharacter_IsLineBreakOrPrintableAscii()
    {
        List<string> offenders = [];
        foreach (SchemaScript script in EmbeddedSchemaScripts.Load())
        {
            for (int i = 0; i < script.Text.Length; i++)
            {
                char c = script.Text[i];
                if (c != LineFeed && c != CarriageReturn && c is not (>= ' ' and <= '~'))
                {
                    offenders.Add(script.Name + " at " + i);
                }
            }
        }

        Assert.Empty(offenders);
    }

    // Proves no embedded script holds IF NOT EXISTS or IF EXISTS, so no statement can skip an object that is already
    // there. A failure lists each script and the phrases it holds.
    [Fact]
    public void Load_EveryScript_HoldsNoSkipPhrase()
    {
        List<string> offenders = [];
        foreach (SchemaScript script in EmbeddedSchemaScripts.Load())
        {
            foreach (string phrase in SkipPhrases.Find(script.Text))
            {
                offenders.Add(script.Name + ": " + phrase);
            }
        }

        Assert.Empty(offenders);
    }

    // Proves the hash of each embedded script equals its pinned literal, so a merged script that changes by one
    // character fails here.
    [Theory]
    [InlineData("0001-create-schema-journal.sql", "b781b81528b0f37d584353905bb587f5a247c80778c4ba45deecf4c11947f5ec")]
    [InlineData("0002-create-job-tables.sql", "f046f069d2062ae08ed54d51f2a6132e37c63fffb86cda98df481364a4cddd53")]
    public void Load_ScriptHash_EqualsPinnedLiteral(string name, string expected)
    {
        SchemaScript script = EmbeddedSchemaScripts.Load()
            .Single(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));

        Assert.Equal(expected, SchemaScriptHash.Compute(script.Text));
    }
}
