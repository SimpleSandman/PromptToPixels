using Microsoft.EntityFrameworkCore;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests the generated PromptToPixelsDbContext against a scratch database with the schema: it opens and queries each
/// entity set, and its model maps exactly the tables and columns the server's catalog reports.
/// </summary>
/// <remarks>
/// Interview angle: checking a generated model against the database, not against itself. The drift test shows that the
/// files equal a fresh scaffold, but a scaffold could still map the wrong thing. Here the context is built from options
/// the way application code would build it, it runs real queries, and every table and column pair its model maps is
/// compared with what information_schema lists for the three tables, so a column that the model drops, adds, or renames
/// fails a test.
/// </remarks>
public class GeneratedContextTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves a context built from options with UseNpgsql opens the scratch database and counts zero rows in each of the
    // three entity sets, so every set maps to a table that exists.
    [Fact]
    public async Task Context_EachEntitySet_CountsZero()
    {
        await using PromptToPixelsDbContext context = CreateContext();

        Assert.Equal(0, await context.Set<Job>().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await context.Set<JobStage>().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await context.Set<JobEvent>().CountAsync(TestContext.Current.CancellationToken));
    }

    // Proves the sorted table.column pairs the model maps equal the sorted pairs the catalog lists for the three tables:
    // 31 pairs.
    [Fact]
    public async Task Model_TableColumnPairs_EqualCatalog()
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT table_name::text || '.' || column_name::text FROM information_schema.columns"
                + " WHERE table_schema = 'public' AND table_name IN ('jobs', 'job_stages', 'job_events')");
        string[] catalogPairs = rows.Select(row => row[0]).Order(StringComparer.Ordinal).ToArray();

        await using PromptToPixelsDbContext context = CreateContext();
        string[] modelPairs = context.Model
            .GetEntityTypes()
            .SelectMany(entity => entity.GetProperties().Select(property => entity.GetTableName() + "." + property.GetColumnName()))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(31, catalogPairs.Length);
        Assert.Equal(catalogPairs, modelPairs);
    }

    // Proves the distinct table names the model maps are exactly the three job tables, so the journal is not mapped.
    [Fact]
    public async Task Model_TableNames_AreTheThreeJobTables()
    {
        await using PromptToPixelsDbContext context = CreateContext();

        string[] tableNames = context.Model
            .GetEntityTypes()
            .Select(entity => entity.GetTableName() ?? "")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        string[] expected = ["job_events", "job_stages", "jobs"];
        Assert.Equal(expected, tableNames);
    }

    // Builds the context the way application code would: options from a builder on which UseNpgsql is called with the
    // fixture's connection string. The caller disposes it.
    private PromptToPixelsDbContext CreateContext()
    {
        DbContextOptionsBuilder<PromptToPixelsDbContext> builder = new();
        builder.UseNpgsql(ConnectionString);
        return new PromptToPixelsDbContext(builder.Options);
    }
}
