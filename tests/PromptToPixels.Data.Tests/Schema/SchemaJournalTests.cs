using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests the constraints of schema_journal by inserting rows, and the two rows the fixture's run recorded.
/// </summary>
/// <remarks>
/// Interview angle: a table that guards its own data. The runner only ever writes a 64-digit lower-case hash, and the
/// check makes the database refuse anything else too, down to a trailing line feed. The rows inserted here use script
/// names that no other test of the class uses, so the tests cannot collide. Every refused row leaves one error line in
/// the log of the Postgres container, which is expected.
/// </remarks>
public class SchemaJournalTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;

    // Sixteen hexadecimal digits. Four of them in a row make a valid hash.
    private const string SixteenDigits = "0123456789abcdef";

    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves the valid journal row of the test data is accepted.
    [Fact]
    public async Task Insert_ValidRow_IsAccepted()
    {
        Assert.Equal(1, await SchemaRow.JournalRow().InsertAsync(ConnectionString));
    }

    // Proves a hash of any other shape is refused by ck_schema_journal_sha256: one digit too few or too many, an
    // upper-case letter, a letter beyond f, a trailing line feed, and an empty text.
    [Theory]
    [InlineData("SixtyThreeDigits")]
    [InlineData("SixtyFiveDigits")]
    [InlineData("UpperCaseA")]
    [InlineData("LetterG")]
    [InlineData("TrailingLineFeed")]
    [InlineData("Empty")]
    public async Task Insert_HashOfOtherShape_IsRefusedByHashCheck(string caseName)
    {
        string valid = string.Concat(Enumerable.Repeat(SixteenDigits, 4));
        string sha256 = caseName switch
        {
            "SixtyThreeDigits" => valid[..63],
            "SixtyFiveDigits" => valid + "0",
            "UpperCaseA" => "A" + valid[1..],
            "LetterG" => "g" + valid[1..],
            "TrailingLineFeed" => valid + LineFeed,
            "Empty" => "",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        SchemaRow row = SchemaRow.JournalRow().With("script_name", "0004-a.sql").With("sha256", sha256);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_schema_journal_sha256",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the three columns refuses NULL, with the server naming the column.
    [Theory]
    [InlineData("script_name")]
    [InlineData("applied_at")]
    [InlineData("sha256")]
    public async Task Insert_RequiredColumnNull_IsRefusedNamingColumn(string column)
    {
        SchemaRow row = SchemaRow.JournalRow().With("script_name", "0005-b.sql").With(column, null);

        await SchemaAssert.RefusedForColumnAsync(column, () => row.InsertAsync(ConnectionString));
    }

    // Proves a second row with the same script name is refused by pk_schema_journal.
    [Fact]
    public async Task Insert_SameScriptNameTwice_IsRefusedByPrimaryKey()
    {
        SchemaRow row = SchemaRow.JournalRow().With("script_name", "0006-c.sql");
        await row.InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync("23505", "pk_schema_journal", () => row.InsertAsync(ConnectionString));
    }

    // Proves the fixture's run recorded a row for each embedded script, with its pinned hash and the fixed time. Rows
    // inserted by the other tests of this class are left out by name.
    [Fact]
    public async Task Fixture_Journal_HoldsBothEmbeddedScripts()
    {
        IReadOnlyList<JournalEntry> journal = await SchemaQuery.JournalAsync(ConnectionString);

        JournalEntry[] expected =
        [
            new(
                "0001-create-schema-journal.sql",
                FixedTime.Value,
                "b781b81528b0f37d584353905bb587f5a247c80778c4ba45deecf4c11947f5ec"),
            new(
                "0002-create-job-tables.sql",
                FixedTime.Value,
                "f046f069d2062ae08ed54d51f2a6132e37c63fffb86cda98df481364a4cddd53"),
        ];
        string[] embeddedNames = ["0001-create-schema-journal.sql", "0002-create-job-tables.sql"];
        JournalEntry[] recorded = journal
            .Where(entry => embeddedNames.Contains(entry.ScriptName, StringComparer.Ordinal))
            .ToArray();
        Assert.Equal(expected, recorded);
    }
}
