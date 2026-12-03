using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests SchemaScriptList.Order: the sort by name, the argument checks, and the rules for names, texts, and numbers.
/// </summary>
/// <remarks>
/// Interview angle: validation with no database at all. Every rule a list can break is checked in memory before the
/// runner opens a connection, so each row here is a plain list of scripts, and none is ever run. Each row breaks one
/// rule, and the test asserts the rule and the script it names, never the wording of the message.
/// </remarks>
public class SchemaScriptListTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;

    // The text of every script here unless a row says otherwise. None of them is ever run.
    private const string AnyText = "SELECT 1;";

    // Proves scripts given in a mixed order come back sorted by name.
    [Theory]
    [InlineData("TwoReversed")]
    [InlineData("ThreeMixed")]
    public void Order_MixedOrder_ReturnsNameOrder(string caseName)
    {
        (string[] given, string[] expected) = caseName switch
        {
            "TwoReversed" => (new[] { "0002-b.sql", "0001-a.sql" }, new[] { "0001-a.sql", "0002-b.sql" }),
            "ThreeMixed" => (
                new[] { "0003-c.sql", "0001-a.sql", "0002-b.sql" },
                new[] { "0001-a.sql", "0002-b.sql", "0003-c.sql" }),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        IReadOnlyList<SchemaScript> ordered = SchemaScriptList.Order(Scripts(given));

        Assert.Equal(expected, ordered.Select(script => script.Name));
    }

    // Proves an empty list gives an empty list.
    [Fact]
    public void Order_EmptyList_ReturnsEmptyList()
    {
        Assert.Empty(SchemaScriptList.Order([]));
    }

    // Proves a null list is refused with ArgumentNullException naming it.
    [Fact]
    public void Order_NullList_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("scripts", () => SchemaScriptList.Order(null!));
    }

    // Proves a list with a null entry is refused with exactly ArgumentException naming the list.
    [Fact]
    public void Order_NullEntry_ThrowsArgumentException()
    {
        SchemaScript[] scripts = [new SchemaScript("0001-a.sql", AnyText), null!];

        Assert.Throws<ArgumentException>("scripts", () => SchemaScriptList.Order(scripts));
    }

    // Proves a name that is not valid is refused with NameInvalid naming it, alone and after a valid script.
    [Theory]
    [InlineData("ShortNumber", "1-a.sql")]
    [InlineData("UpperCaseAfterValid", "0002-B.sql")]
    public void Order_InvalidName_ThrowsNameInvalid(string caseName, string expectedName)
    {
        SchemaScript[] scripts = caseName switch
        {
            "ShortNumber" => Scripts("1-a.sql"),
            "UpperCaseAfterValid" => Scripts("0001-a.sql", "0002-B.sql"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        AssertBroken(scripts, SchemaScriptRule.NameInvalid, expectedName, null);
    }

    // Proves a text that is empty, one space, or a line feed and a space is refused with TextEmpty naming the script,
    // also when the script comes after a valid one.
    [Theory]
    [InlineData("Empty", "0001-a.sql")]
    [InlineData("OneSpace", "0001-a.sql")]
    [InlineData("LineFeedAndSpaceAfterValid", "0002-b.sql")]
    public void Order_EmptyOrBlankText_ThrowsTextEmpty(string caseName, string expectedName)
    {
        SchemaScript[] scripts = caseName switch
        {
            "Empty" => [new SchemaScript("0001-a.sql", "")],
            "OneSpace" => [new SchemaScript("0001-a.sql", " ")],
            "LineFeedAndSpaceAfterValid" =>
                [new SchemaScript("0001-a.sql", AnyText), new SchemaScript("0002-b.sql", LineFeed + " ")],
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        AssertBroken(scripts, SchemaScriptRule.TextEmpty, expectedName, null);
    }

    // Proves a number that appears twice is refused with NumberRepeated, naming the later script in name order and, as
    // the related name, the earlier one, also when the two come in reverse order and when both names are equal.
    [Theory]
    [InlineData("TwoOnes", "0001-b.sql", "0001-a.sql")]
    [InlineData("TwoTwosReversed", "0002-c.sql", "0002-b.sql")]
    [InlineData("SameNameTwice", "0001-a.sql", "0001-a.sql")]
    public void Order_NumberTwice_ThrowsNumberRepeated(string caseName, string expectedName, string expectedRelated)
    {
        SchemaScript[] scripts = caseName switch
        {
            "TwoOnes" => Scripts("0001-a.sql", "0001-b.sql"),
            "TwoTwosReversed" => Scripts("0001-a.sql", "0002-c.sql", "0002-b.sql"),
            "SameNameTwice" => Scripts("0001-a.sql", "0001-a.sql"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        AssertBroken(scripts, SchemaScriptRule.NumberRepeated, expectedName, expectedRelated);
    }

    // Proves a missing number is refused with NumberMissing naming the first script that does not stand at its number:
    // a list that starts at 2, a gap after 1, and a list that starts at 0.
    [Theory]
    [InlineData("StartsAtTwo", "0002-a.sql")]
    [InlineData("GapAfterOne", "0003-c.sql")]
    [InlineData("StartsAtZero", "0000-a.sql")]
    public void Order_NumberMissing_ThrowsNumberMissing(string caseName, string expectedName)
    {
        SchemaScript[] scripts = caseName switch
        {
            "StartsAtTwo" => Scripts("0002-a.sql"),
            "GapAfterOne" => Scripts("0001-a.sql", "0003-c.sql"),
            "StartsAtZero" => Scripts("0000-a.sql"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        AssertBroken(scripts, SchemaScriptRule.NumberMissing, expectedName, null);
    }

    // Proves Order sorts a copy: after the call, the caller's list still holds its scripts in the order given.
    [Fact]
    public void Order_CallersList_IsNotChanged()
    {
        SchemaScript[] scripts = Scripts("0002-b.sql", "0001-a.sql");

        SchemaScriptList.Order(scripts);

        string[] expected = ["0002-b.sql", "0001-a.sql"];
        Assert.Equal(expected, scripts.Select(script => script.Name));
    }

    // Builds one script for each name, each with the text that is never run.
    private static SchemaScript[] Scripts(params string[] names)
    {
        return names.Select(name => new SchemaScript(name, AnyText)).ToArray();
    }

    // Asserts that Order refuses the list with the rule and the names, as a check that ran before any script: no
    // applied script and no PostgreSQL error inside.
    private static void AssertBroken(
        SchemaScript[] scripts,
        SchemaScriptRule expectedRule,
        string expectedName,
        string? expectedRelated)
    {
        SchemaScriptException exception = Assert.Throws<SchemaScriptException>(() => SchemaScriptList.Order(scripts));

        Assert.Equal(expectedRule, exception.Rule);
        Assert.Equal(expectedName, exception.ScriptName);
        Assert.Equal(expectedRelated, exception.RelatedScriptName);
        Assert.Empty(exception.AppliedScriptNames);
        Assert.Null(exception.InnerException);
    }
}
