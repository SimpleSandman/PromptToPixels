using PromptToPixels.Data.Scaffolding;
using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests that ModelScaffolder.ScaffoldAsync leaves no scratch database behind on the server.
/// </summary>
/// <remarks>
/// Interview angle: proving cleanup by looking at the server. The scaffold creates a database, applies the schema,
/// scaffolds, and drops the database. This test lists the scratch databases on the server before and after one call and
/// expects the same list. Other classes create and drop scratch databases in parallel, so this class is the one member of
/// a collection that never runs at the same time as another test of the assembly. The check is exact only while nothing
/// outside this test run creates scratch databases on the same server.
/// </remarks>
[Collection(SerialDatabaseCollection.Name)]
public class ScaffoldLeftoverTests
{
    // Proves the sorted names of the scratch databases on the server are the same before and after one scaffold, so the
    // scaffold dropped the database it created.
    [Fact]
    public async Task ScaffoldAsync_ScratchDatabases_SameBeforeAndAfter()
    {
        string server = TestDatabaseSettings.Read().ConnectionString;
        string[] before = await ScratchDatabaseNamesAsync(server);

        await ModelScaffolder.ScaffoldAsync(server, FixedTime.Value, TestContext.Current.CancellationToken);

        string[] after = await ScratchDatabaseNamesAsync(server);
        Assert.Equal(before, after);
    }

    // The names of the databases on the server that start with the scratch prefix, sorted ordinally. The prefix is
    // matched in code with an ordinal comparison, so it is matched exactly as ScratchDatabaseName defines it.
    private static async Task<string[]> ScratchDatabaseNamesAsync(string serverConnectionString)
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            serverConnectionString,
            "SELECT datname::text FROM pg_database");
        return rows
            .Select(row => row[0])
            .Where(name => name.StartsWith(ScratchDatabaseName.Prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
