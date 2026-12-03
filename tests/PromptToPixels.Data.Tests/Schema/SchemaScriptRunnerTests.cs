using Npgsql;

using PromptToPixels.Data.Schema;
using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests SchemaScriptRunner.ApplyAsync against empty scratch databases: what a run applies and records, the journal
/// checks, one transaction per script, the time it stores, and its argument checks.
/// </summary>
/// <remarks>
/// Interview angle: proving that a failed run leaves a known state. Each test creates its own empty database with
/// <c>await using</c>, so it is dropped even when an assertion fails. The scripts are tiny tables named alpha, beta,
/// gamma, and delta. After a failure the test asks the server which tables exist and what the journal holds, so a
/// rollback is shown by its effect, not assumed. A failure is asserted by its rule and its script, never by the wording
/// of its message.
/// </remarks>
public class SchemaScriptRunnerTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // A connection string that leads nowhere: no server listens on port 1, and it holds no password.
    private const string NowhereConnectionString = "Host=127.0.0.1;Port=1;Database=prompttopixels;Username=nobody";

    // The name of the embedded script that creates the journal.
    private const string JournalScriptName = "0001-create-schema-journal.sql";

    // The pinned hash of the embedded journal script.
    private const string JournalScriptHash = "b781b81528b0f37d584353905bb587f5a247c80778c4ba45deecf4c11947f5ec";

    // The texts of the small scripts, and the pinned hashes of two of them.
    private const string CreateAlpha = "CREATE TABLE alpha (id integer NOT NULL);";
    private const string CreateBeta = "CREATE TABLE beta (id integer NOT NULL);";
    private const string CreateDelta = "CREATE TABLE delta (id integer NOT NULL);";
    private const string AlphaHash = "ec1d2bcd3ab8f9d6d375bd373bbe96f3906ce2766b0665017b53d331e3468c67";
    private const string DeltaHash = "fd324f53535d929bf23cddc12bee1450ae1ef00cfbe941c6abc60fc6928678ec";

    // Proves the first run applies both scripts in order, creates both tables, and records each script with its hash and
    // the fixed time.
    [Fact]
    public async Task ApplyAsync_FirstRun_AppliesBothAndRecordsHashes()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();

        IReadOnlyList<string> applied = await ApplyAsync(database, FirstRunScripts());

        string[] expectedApplied = [JournalScriptName, "0002-create-alpha.sql"];
        Assert.Equal(expectedApplied, applied);
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('alpha') IS NOT NULL"));
        JournalEntry[] expectedJournal =
        [
            new(JournalScriptName, FixedTime.Value, JournalScriptHash),
            new("0002-create-alpha.sql", FixedTime.Value, AlphaHash),
        ];
        Assert.Equal(expectedJournal, await SchemaQuery.JournalAsync(database.ConnectionString));
    }

    // Proves a second run with the same list and a later time applies nothing, and the journal keeps its two rows with
    // the first run's time.
    [Fact]
    public async Task ApplyAsync_SecondRunSameList_AppliesNothing()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());
        DateTimeOffset later = new(2026, 6, 7, 8, 9, 10, TimeSpan.Zero);

        IReadOnlyList<string> applied = await SchemaScriptRunner.ApplyAsync(
            database.ConnectionString,
            FirstRunScripts(),
            later,
            TestContext.Current.CancellationToken);

        Assert.Empty(applied);
        IReadOnlyList<JournalEntry> journal = await SchemaQuery.JournalAsync(database.ConnectionString);
        Assert.Equal(2, journal.Count);
        Assert.All(journal, entry => Assert.Equal(FixedTime.Value, entry.AppliedAt));
    }

    // Proves a run with one script added after the applied ones applies only that script.
    [Fact]
    public async Task ApplyAsync_ScriptAdded_AppliesOnlyIt()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());

        IReadOnlyList<string> applied = await ApplyAsync(
            database,
            [JournalScript(), Script("0002-create-alpha.sql", CreateAlpha), Script("0003-create-beta.sql", CreateBeta)]);

        string[] expected = ["0003-create-beta.sql"];
        Assert.Equal(expected, applied);
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('beta') IS NOT NULL"));
    }

    // Proves an empty list in an empty database applies nothing and creates no journal.
    [Fact]
    public async Task ApplyAsync_EmptyListEmptyDatabase_CreatesNothing()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();

        IReadOnlyList<string> applied = await ApplyAsync(database, []);

        Assert.Empty(applied);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
    }

    // Proves a script whose second statement fails gives ScriptFailed with the server's error inside, names only the
    // journal script as applied, and leaves no table from its first statement and no journal row of its own.
    [Fact]
    public async Task ApplyAsync_SecondStatementFails_ThrowsScriptFailedAndRollsBack()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        SchemaScript gammaTwice = Script(
            "0002-create-gamma-twice.sql",
            "CREATE TABLE gamma (id integer NOT NULL); CREATE TABLE gamma (id integer NOT NULL);");

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(database, [JournalScript(), gammaTwice]));

        Assert.Equal(SchemaScriptRule.ScriptFailed, exception.Rule);
        Assert.Equal("0002-create-gamma-twice.sql", exception.ScriptName);
        PostgresException refusal = Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
        Assert.Equal("42P07", refusal.SqlState);
        string[] expectedApplied = [JournalScriptName];
        Assert.Equal(expectedApplied, exception.AppliedScriptNames);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('gamma') IS NOT NULL"));
        Assert.Single(await SchemaQuery.JournalAsync(database.ConnectionString));
    }

    // Proves a failed script stops the run: the script after it never runs.
    [Fact]
    public async Task ApplyAsync_ScriptFails_LaterScriptsDoNotRun()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(
                database,
                [
                    JournalScript(),
                    Script("0002-select-missing.sql", "SELECT * FROM missing_table;"),
                    Script("0003-create-beta.sql", CreateBeta),
                ]));

        Assert.Equal(SchemaScriptRule.ScriptFailed, exception.Rule);
        Assert.Equal("0002-select-missing.sql", exception.ScriptName);
        PostgresException refusal = Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
        Assert.Equal("42P01", refusal.SqlState);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('beta') IS NOT NULL"));
    }

    // Proves a first script that does not create the journal gives JournalNotCreated, and that its own table is rolled
    // back with it.
    [Fact]
    public async Task ApplyAsync_FirstScriptCreatesNoJournal_ThrowsJournalNotCreated()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(database, [Script("0001-create-alpha.sql", CreateAlpha)]));

        Assert.Equal(SchemaScriptRule.JournalNotCreated, exception.Rule);
        Assert.Equal("0001-create-alpha.sql", exception.ScriptName);
        Assert.Empty(exception.AppliedScriptNames);
        Assert.Null(exception.InnerException);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('alpha') IS NOT NULL"));
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
    }

    // Proves a journal row that cannot be inserted rolls back the script it belongs to: neither the wrong journal nor
    // alpha is left, so the script and its journal row share one transaction.
    [Fact]
    public async Task ApplyAsync_JournalInsertFails_ScriptRolledBackToo()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        SchemaScript wrongJournal = Script(
            "0001-create-wrong-journal.sql",
            "CREATE TABLE schema_journal (wrong_column text); CREATE TABLE alpha (id integer NOT NULL);");

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(database, [wrongJournal]));

        Assert.Equal(SchemaScriptRule.ScriptFailed, exception.Rule);
        Assert.Equal("0001-create-wrong-journal.sql", exception.ScriptName);
        PostgresException refusal = Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
        Assert.Equal("42703", refusal.SqlState);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('alpha') IS NOT NULL"));
    }

    // Proves an applied script whose text changed gives AppliedScriptChanged before any script runs: the new script
    // after it is not applied and the journal is unchanged.
    [Fact]
    public async Task ApplyAsync_AppliedScriptChanged_ThrowsBeforeAnyScript()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(
                database,
                [
                    JournalScript(),
                    Script("0002-create-alpha.sql", "CREATE TABLE alpha (id bigint NOT NULL);"),
                    Script("0003-create-beta.sql", CreateBeta),
                ]));

        Assert.Equal(SchemaScriptRule.AppliedScriptChanged, exception.Rule);
        Assert.Equal("0002-create-alpha.sql", exception.ScriptName);
        Assert.Empty(exception.AppliedScriptNames);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('beta') IS NOT NULL"));
        Assert.Equal(2, (await SchemaQuery.JournalAsync(database.ConnectionString)).Count);
    }

    // Proves a script applied with line feeds counts as unchanged when it comes back with a carriage return and a line
    // feed at the end of each line, as a checkout on Windows gives it.
    [Fact]
    public async Task ApplyAsync_OnlyLineEndingsChanged_AppliesNothing()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        const string firstLine = "CREATE TABLE alpha (";
        const string secondLine = "    id integer NOT NULL);";
        await ApplyAsync(
            database,
            [JournalScript(), Script("0002-create-alpha.sql", firstLine + LineFeed + secondLine)]);

        IReadOnlyList<string> applied = await ApplyAsync(
            database,
            [JournalScript(), Script("0002-create-alpha.sql", firstLine + CarriageReturn + LineFeed + secondLine)]);

        Assert.Empty(applied);
    }

    // Proves a journal row whose script is not in the list gives JournalRowUnknown naming that row.
    [Fact]
    public async Task ApplyAsync_JournalRowNotInList_ThrowsJournalRowUnknown()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(database, [JournalScript()]));

        Assert.Equal(SchemaScriptRule.JournalRowUnknown, exception.Rule);
        Assert.Equal("0002-create-alpha.sql", exception.ScriptName);
        Assert.Null(exception.RelatedScriptName);
        Assert.Empty(exception.AppliedScriptNames);
    }

    // Proves a pending script that sorts before an applied one gives AppliedOutOfOrder, naming the pending script and,
    // as the related name, the applied one after it, and that the pending script is not applied.
    [Fact]
    public async Task ApplyAsync_PendingScriptBeforeApplied_ThrowsAppliedOutOfOrder()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());
        await SchemaRow.JournalRow()
            .With("script_name", "0004-create-delta.sql")
            .With("sha256", DeltaHash)
            .InsertAsync(database.ConnectionString);

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(
                database,
                [
                    JournalScript(),
                    Script("0002-create-alpha.sql", CreateAlpha),
                    Script("0003-create-beta.sql", CreateBeta),
                    Script("0004-create-delta.sql", CreateDelta),
                ]));

        Assert.Equal(SchemaScriptRule.AppliedOutOfOrder, exception.Rule);
        Assert.Equal("0003-create-beta.sql", exception.ScriptName);
        Assert.Equal("0004-create-delta.sql", exception.RelatedScriptName);
        Assert.Empty(exception.AppliedScriptNames);
        Assert.False(await TableExistsAsync(database, "SELECT to_regclass('beta') IS NOT NULL"));
    }

    // Proves a list rule is checked before any connection: with a connection string that leads nowhere, a bad name gives
    // NameInvalid. A connection attempt would have ended in another exception.
    [Fact]
    public async Task ApplyAsync_InvalidName_ThrowsBeforeConnecting()
    {
        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => SchemaScriptRunner.ApplyAsync(
                NowhereConnectionString,
                [Script("not a valid name", CreateAlpha)],
                FixedTime.Value,
                TestContext.Current.CancellationToken));

        Assert.Equal(SchemaScriptRule.NameInvalid, exception.Rule);
    }

    // Proves a time given at another offset is stored as the same moment in UTC, in every journal row of the run.
    [Fact]
    public async Task ApplyAsync_TimeWithOffset_StoresUtc()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        DateTimeOffset atPlusTwo = new(2026, 3, 4, 7, 6, 5, TimeSpan.FromHours(2));

        await SchemaScriptRunner.ApplyAsync(
            database.ConnectionString,
            FirstRunScripts(),
            atPlusTwo,
            TestContext.Current.CancellationToken);

        DateTimeOffset expected = new(2026, 3, 4, 5, 6, 5, TimeSpan.Zero);
        IReadOnlyList<JournalEntry> journal = await SchemaQuery.JournalAsync(database.ConnectionString);
        Assert.Equal(2, journal.Count);
        Assert.All(journal, entry => Assert.Equal(expected, entry.AppliedAt));
    }

    // Proves the known limit of a lost journal: after the journal is dropped, the same run applies the journal script
    // again and then fails at the second script, whose table is still there, leaving a journal of one row.
    [Fact]
    public async Task ApplyAsync_JournalDropped_FailsAtSecondScript()
    {
        await using ScratchDatabase database = await CreateEmptyAsync();
        await ApplyAsync(database, FirstRunScripts());
        await SchemaQuery.ExecuteAsync(database.ConnectionString, "DROP TABLE schema_journal");

        SchemaScriptException exception = await Assert.ThrowsAsync<SchemaScriptException>(
            () => ApplyAsync(database, FirstRunScripts()));

        Assert.Equal(SchemaScriptRule.ScriptFailed, exception.Rule);
        Assert.Equal("0002-create-alpha.sql", exception.ScriptName);
        PostgresException refusal = Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
        Assert.Equal("42P07", refusal.SqlState);
        string[] expectedApplied = [JournalScriptName];
        Assert.Equal(expectedApplied, exception.AppliedScriptNames);
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
        Assert.Single(await SchemaQuery.JournalAsync(database.ConnectionString));
    }

    // Proves a null connection string is refused with ArgumentNullException naming it.
    [Fact]
    public async Task ApplyAsync_NullConnectionString_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "connectionString",
            () => SchemaScriptRunner.ApplyAsync(null!, [], FixedTime.Value, TestContext.Current.CancellationToken));
    }

    // Proves a null list is refused with ArgumentNullException naming it.
    [Fact]
    public async Task ApplyAsync_NullList_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "scripts",
            () => SchemaScriptRunner.ApplyAsync(
                NowhereConnectionString,
                null!,
                FixedTime.Value,
                TestContext.Current.CancellationToken));
    }

    // Proves an empty connection string, and one of a single space, are refused with exactly ArgumentException naming
    // it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ApplyAsync_EmptyOrBlankConnectionString_ThrowsArgumentException(string connectionString)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "connectionString",
            () => SchemaScriptRunner.ApplyAsync(connectionString, [], FixedTime.Value, TestContext.Current.CancellationToken));
    }

    // Creates an empty scratch database on the server the test settings name.
    private static Task<ScratchDatabase> CreateEmptyAsync()
    {
        return ScratchDatabase.CreateAsync(
            TestDatabaseSettings.Read().ConnectionString,
            TestContext.Current.CancellationToken);
    }

    // Applies the scripts to the database with the fixed time.
    private static Task<IReadOnlyList<string>> ApplyAsync(ScratchDatabase database, IReadOnlyList<SchemaScript> scripts)
    {
        return SchemaScriptRunner.ApplyAsync(
            database.ConnectionString,
            scripts,
            FixedTime.Value,
            TestContext.Current.CancellationToken);
    }

    // Runs a to_regclass query from a literal and returns whether the table exists.
    private static Task<bool> TableExistsAsync(ScratchDatabase database, string sql)
    {
        return SchemaQuery.ScalarAsync<bool>(database.ConnectionString, sql);
    }

    // The scripts of the first run: the journal script and alpha.
    private static SchemaScript[] FirstRunScripts()
    {
        return [JournalScript(), Script("0002-create-alpha.sql", CreateAlpha)];
    }

    // The embedded script that creates the journal, taken by its name.
    private static SchemaScript JournalScript()
    {
        return EmbeddedSchemaScripts.Load()
            .Single(script => string.Equals(script.Name, JournalScriptName, StringComparison.Ordinal));
    }

    // A script built here.
    private static SchemaScript Script(string name, string text)
    {
        return new SchemaScript(name, text);
    }
}
