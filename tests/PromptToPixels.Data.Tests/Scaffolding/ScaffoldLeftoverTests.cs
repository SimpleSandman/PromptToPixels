using NpgsqlTypes;

using PromptToPixels.Data.Scaffolding;
using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests that ModelScaffolder.ScaffoldAndDropAsync and ModelScaffolder.ScaffoldAsync drop the scratch database they
/// scaffold from, checked on the server by that database's name.
/// </summary>
/// <remarks>
/// Interview angle: proving cleanup without a race. A check that lists every scratch database before and after a call
/// also sees the databases that other test classes create and drop at the same time, so it can fail although nothing was
/// left behind. These tests ask the server's catalog of databases for one name only: the name of a database the test
/// created itself, or the name the scaffold reports. So the check holds while other classes create and drop scratch
/// databases at the same time, and the class needs no collection of its own.
/// </remarks>
public class ScaffoldLeftoverTests
{
    // Proves a scratch database the test created is in the catalog by name before ScaffoldAndDropAsync and not after it.
    // The test's own await using disposes the database again after the last assertion, and that disposal throws nothing,
    // or the test would fail.
    [Fact]
    public async Task ScaffoldAndDropAsync_OwnDatabase_IsListedBeforeAndGoneAfter()
    {
        string server = TestDatabaseSettings.Read().ConnectionString;
        await using ScratchDatabase database = await ScratchDatabase.CreateWithSchemaAsync(
            server,
            FixedTime.Value,
            TestContext.Current.CancellationToken);
        Assert.Equal(1L, await CountDatabasesNamedAsync(server, database.Name));

        await ModelScaffolder.ScaffoldAndDropAsync(database);

        Assert.Equal(0L, await CountDatabasesNamedAsync(server, database.Name));
    }

    // Proves the name ScaffoldAsync reports has the scratch shape, and that the catalog holds no database of that name
    // after the call.
    [Fact]
    public async Task ScaffoldAsync_ReportedDatabase_HasScratchNameAndIsGone()
    {
        string server = TestDatabaseSettings.Read().ConnectionString;

        ModelScaffoldResult result = await ModelScaffolder.ScaffoldAsync(
            server,
            FixedTime.Value,
            TestContext.Current.CancellationToken);

        Assert.True(ScratchDatabaseName.IsValid(result.DroppedDatabaseName));
        Assert.Equal(0L, await CountDatabasesNamedAsync(server, result.DroppedDatabaseName));
    }

    // Returns how many rows of the server's catalog of databases have the given name: 1 when the database exists, 0 when
    // it is gone. The name is passed as a parameter, and the read and its filter by name stand on one line.
    private static Task<long> CountDatabasesNamedAsync(string serverConnectionString, string name)
    {
        return SchemaQuery.ScalarAsync<long>(
            serverConnectionString,
            "SELECT count(*) FROM pg_database WHERE datname = @name",
            ("name", NpgsqlDbType.Text, name));
    }
}
