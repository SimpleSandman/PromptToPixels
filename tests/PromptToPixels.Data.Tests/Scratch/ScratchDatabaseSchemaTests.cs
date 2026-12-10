using NpgsqlTypes;

using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests ScratchDatabase.CreateWithSchemaAsync against the local Postgres, its argument check, and eight scratch
/// databases created at the same moment.
/// </summary>
/// <remarks>
/// Interview angle: integration tests that clean up after themselves, also when something fails part of the way. Each
/// database made here is dropped by <c>await using</c>, and the test that creates eight at once drops every database
/// whose creation succeeded in a <c>finally</c> block, even when another creation or an assertion failed. That test shows
/// on every run that eight creations at once worked this time. It cannot show that they always will.
/// </remarks>
public class ScratchDatabaseSchemaTests
{
    // The number of databases the concurrency test creates at the same moment.
    private const int ConcurrentCount = 8;

    // Proves CreateWithSchemaAsync, given a time at offset +02:00, applies both embedded scripts: the four tables exist,
    // and the journal holds exactly the two scripts with their pinned hashes and the same moment in UTC.
    [Fact]
    public async Task CreateWithSchemaAsync_TimeWithOffset_AppliesBothScriptsAtFixedTime()
    {
        DateTimeOffset atPlusTwo = new(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2));

        await using ScratchDatabase database = await ScratchDatabase.CreateWithSchemaAsync(
            ServerConnectionString(),
            atPlusTwo,
            TestContext.Current.CancellationToken);

        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('jobs') IS NOT NULL"));
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('job_stages') IS NOT NULL"));
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('job_events') IS NOT NULL"));
        Assert.True(await TableExistsAsync(database, "SELECT to_regclass('schema_journal') IS NOT NULL"));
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
        Assert.Equal(expected, await SchemaQuery.JournalAsync(database.ConnectionString));
    }

    // Proves the database CreateWithSchemaAsync returns has a scratch name, is listed by the server, and is gone after
    // DisposeAsync. The await using only drops it if an assertion fails first.
    [Fact]
    public async Task CreateWithSchemaAsync_Database_HasScratchNameAndIsDroppedOnDispose()
    {
        string server = ServerConnectionString();
        await using ScratchDatabase database = await ScratchDatabase.CreateWithSchemaAsync(
            server,
            FixedTime.Value,
            TestContext.Current.CancellationToken);

        Assert.True(ScratchDatabaseName.IsValid(database.Name));
        Assert.Equal(1L, await CountDatabasesNamedAsync(server, database.Name));

        await database.DisposeAsync();

        Assert.Equal(0L, await CountDatabasesNamedAsync(server, database.Name));
    }

    // Proves a null connection string is refused with ArgumentNullException naming it, the check CreateAsync makes.
    [Fact]
    public async Task CreateWithSchemaAsync_NullConnectionString_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            "serverConnectionString",
            () => ScratchDatabase.CreateWithSchemaAsync(null!, FixedTime.Value, TestContext.Current.CancellationToken));
    }

    // Proves an empty connection string, and one of a single space, are refused with exactly ArgumentException naming
    // it, the check CreateAsync makes.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CreateWithSchemaAsync_EmptyOrBlankConnectionString_ThrowsArgumentException(string serverConnectionString)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            "serverConnectionString",
            () => ScratchDatabase.CreateWithSchemaAsync(
                serverConnectionString,
                FixedTime.Value,
                TestContext.Current.CancellationToken));
    }

    // Proves eight CreateAsync calls started before any of them is awaited all succeed, with eight different names that
    // the server lists. Every database whose creation succeeded is dropped in the finally block. A failed creation
    // fails the test with its own exception.
    [Fact]
    public async Task CreateAsync_EightAtOnce_AllSucceed()
    {
        string server = ServerConnectionString();
        Task<ScratchDatabase>[] creations = new Task<ScratchDatabase>[ConcurrentCount];
        for (int i = 0; i < creations.Length; i++)
        {
            creations[i] = ScratchDatabase.CreateAsync(server, TestContext.Current.CancellationToken);
        }

        try
        {
            ScratchDatabase[] databases = await Task.WhenAll(creations);

            string[] names = databases.Select(database => database.Name).ToArray();
            Assert.Equal(ConcurrentCount, names.Distinct(StringComparer.Ordinal).Count());
            foreach (string name in names)
            {
                Assert.Equal(1L, await CountDatabasesNamedAsync(server, name));
            }
        }
        finally
        {
            // WhenAll completes only after every creation has finished, so each task here is done. A failed one has no
            // database to drop.
            foreach (Task<ScratchDatabase> creation in creations)
            {
                if (creation.IsCompletedSuccessfully)
                {
                    ScratchDatabase created = await creation;
                    await created.DisposeAsync();
                }
            }
        }
    }

    // The server connection string, read the way the fixtures read it.
    private static string ServerConnectionString()
    {
        return TestDatabaseSettings.Read().ConnectionString;
    }

    // Runs a to_regclass query from a literal and returns whether the table exists.
    private static Task<bool> TableExistsAsync(ScratchDatabase database, string sql)
    {
        return SchemaQuery.ScalarAsync<bool>(database.ConnectionString, sql);
    }

    // Returns how many rows of the server's catalog of databases have the given name: 1 when the database exists, 0 when
    // it is gone. The name is passed as a parameter.
    private static Task<long> CountDatabasesNamedAsync(string serverConnectionString, string name)
    {
        return SchemaQuery.ScalarAsync<long>(
            serverConnectionString,
            "SELECT count(*) FROM pg_database WHERE datname = @name",
            ("name", NpgsqlDbType.Text, name));
    }
}
