using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests SchemaScriptRule's members and SchemaScriptException's constructor: the values it keeps and the nulls it
/// refuses.
/// </summary>
/// <remarks>
/// Interview angle: a failure as data, not as a sentence. The console writes the rule's member name, so the members are
/// pinned by name and order. The exception keeps the rule and the script names for a caller to read, and no test looks
/// at its message.
/// </remarks>
public class SchemaScriptExceptionTests
{
    // Proves the members of SchemaScriptRule are the nine designed names, in order. A member that is added, removed,
    // renamed, or moved fails the comparison.
    [Fact]
    public void SchemaScriptRule_Members_AreTheListedOnesInOrder()
    {
        string[] expected =
        [
            "NameInvalid",
            "TextEmpty",
            "NumberRepeated",
            "NumberMissing",
            "JournalRowUnknown",
            "AppliedOutOfOrder",
            "AppliedScriptChanged",
            "JournalNotCreated",
            "ScriptFailed",
        ];

        Assert.Equal(expected, Enum.GetNames<SchemaScriptRule>());
    }

    // Proves the exception returns the rule, the script name, the related name, the applied names, and the inner
    // exception it was given.
    [Fact]
    public void Constructor_GivenValues_ReturnsThem()
    {
        InvalidOperationException inner = new("inner");
        string[] applied = ["0001-a.sql"];

        SchemaScriptException exception = new(SchemaScriptRule.NumberRepeated, "0002-c.sql", "0002-b.sql", applied, inner);

        Assert.Equal(SchemaScriptRule.NumberRepeated, exception.Rule);
        Assert.Equal("0002-c.sql", exception.ScriptName);
        Assert.Equal("0002-b.sql", exception.RelatedScriptName);
        Assert.Equal(applied, exception.AppliedScriptNames);
        Assert.Same(inner, exception.InnerException);
    }

    // Proves a null script name and a null list of applied names are each refused with ArgumentNullException naming
    // the argument, so AppliedScriptNames is never null.
    [Theory]
    [InlineData("scriptName")]
    [InlineData("appliedScriptNames")]
    public void Constructor_NullArgument_ThrowsArgumentNullException(string argumentName)
    {
        string? scriptName = argumentName == "scriptName" ? null : "0001-a.sql";
        IReadOnlyList<string>? appliedScriptNames = argumentName == "appliedScriptNames" ? null : Array.Empty<string>();

        Assert.Throws<ArgumentNullException>(
            argumentName,
            () => new SchemaScriptException(SchemaScriptRule.NameInvalid, scriptName!, null, appliedScriptNames!, null));
    }
}
