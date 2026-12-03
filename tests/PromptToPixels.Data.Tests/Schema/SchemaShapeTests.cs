using NpgsqlTypes;

using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests the shape the two schema scripts give a database, read from the server's catalogs: the tables, every column's
/// type and nullability, the one identity column, and the name of every constraint.
/// </summary>
/// <remarks>
/// Interview angle: testing the schema the server reports, not the script text. A script that reads right can still
/// build something else, so these tests ask information_schema and pg_constraint what exists in a database the scripts
/// were applied to. Every column and every constraint name is listed as a literal, so a column or a constraint that is
/// added, dropped, renamed, or retyped fails a test.
/// </remarks>
public class SchemaShapeTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves the schema public holds exactly the four tables.
    [Fact]
    public async Task Tables_PublicSchema_AreTheFourListed()
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT DISTINCT table_name FROM information_schema.columns WHERE table_schema = 'public'");

        string[] expected = ["job_events", "job_stages", "jobs", "schema_journal"];
        Assert.Equal(expected, rows.Select(row => row[0]).OrderBy(name => name, StringComparer.Ordinal));
    }

    // Proves no schema other than public holds a table with one of the four names, so no script used another schema.
    [Fact]
    public async Task Tables_OtherSchemas_HoldNoneOfTheFour()
    {
        long count = await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM information_schema.columns"
                + " WHERE table_name IN ('job_events', 'job_stages', 'jobs', 'schema_journal')"
                + " AND table_schema <> 'public'");

        Assert.Equal(0L, count);
    }

    // Proves each column has the listed type and nullability, as information_schema.columns reports them.
    [Theory]
    [InlineData("jobs", "id", "uuid", "NO")]
    [InlineData("jobs", "status", "text", "NO")]
    [InlineData("jobs", "original_prompt", "text", "NO")]
    [InlineData("jobs", "seed", "bigint", "NO")]
    [InlineData("jobs", "workflow_name", "text", "NO")]
    [InlineData("jobs", "requested_by", "text", "YES")]
    [InlineData("jobs", "created_at", "timestamp with time zone", "NO")]
    [InlineData("jobs", "completed_at", "timestamp with time zone", "YES")]
    [InlineData("jobs", "updated_at", "timestamp with time zone", "NO")]
    [InlineData("job_stages", "job_id", "uuid", "NO")]
    [InlineData("job_stages", "stage_type", "text", "NO")]
    [InlineData("job_stages", "sequence", "integer", "NO")]
    [InlineData("job_stages", "status", "text", "NO")]
    [InlineData("job_stages", "attempt_count", "integer", "NO")]
    [InlineData("job_stages", "last_error", "text", "YES")]
    [InlineData("job_stages", "out_of_scope_reason", "text", "YES")]
    [InlineData("job_stages", "started_at", "timestamp with time zone", "YES")]
    [InlineData("job_stages", "completed_at", "timestamp with time zone", "YES")]
    [InlineData("job_stages", "engine", "text", "YES")]
    [InlineData("job_stages", "engine_version", "text", "YES")]
    [InlineData("job_stages", "model_name", "text", "YES")]
    [InlineData("job_stages", "input", "jsonb", "YES")]
    [InlineData("job_stages", "output", "jsonb", "YES")]
    [InlineData("job_stages", "metrics", "jsonb", "YES")]
    [InlineData("job_events", "id", "bigint", "NO")]
    [InlineData("job_events", "job_id", "uuid", "NO")]
    [InlineData("job_events", "stage_type", "text", "YES")]
    [InlineData("job_events", "from_status", "text", "NO")]
    [InlineData("job_events", "to_status", "text", "NO")]
    [InlineData("job_events", "occurred_at", "timestamp with time zone", "NO")]
    [InlineData("job_events", "message", "text", "NO")]
    [InlineData("schema_journal", "script_name", "text", "NO")]
    [InlineData("schema_journal", "applied_at", "timestamp with time zone", "NO")]
    [InlineData("schema_journal", "sha256", "text", "NO")]
    public async Task Column_TypeAndNullability_AreListed(string table, string column, string dataType, string isNullable)
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT data_type, is_nullable FROM information_schema.columns"
                + " WHERE table_schema = 'public' AND table_name = @table AND column_name = @column",
            ("table", NpgsqlDbType.Text, table),
            ("column", NpgsqlDbType.Text, column));

        string[] row = Assert.Single(rows);
        Assert.Equal(dataType, row[0]);
        Assert.Equal(isNullable, row[1]);
    }

    // Proves the schema public has exactly 34 columns, so no column exists beyond the listed ones.
    [Fact]
    public async Task Columns_PublicSchema_Are34()
    {
        long count = await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public'");

        Assert.Equal(34L, count);
    }

    // Proves id of job_events is the only identity column, and that it is generated ALWAYS, so no insert can supply it.
    [Fact]
    public async Task IdentityColumn_OnlyJobEventsId_GeneratedAlways()
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT table_name, column_name, identity_generation FROM information_schema.columns"
                + " WHERE table_schema = 'public' AND is_identity = 'YES'");

        string[] row = Assert.Single(rows);
        string[] expected = ["job_events", "id", "ALWAYS"];
        Assert.Equal(expected, row);
    }

    // Proves each table has exactly the listed check, foreign key, primary key, and unique constraints, by name. The
    // query filters on contype, because the catalog also holds a row for each NOT NULL column.
    [Fact]
    public async Task Constraints_EachTable_AreTheListedNames()
    {
        Dictionary<string, string[]> expected = new(StringComparer.Ordinal)
        {
            ["jobs"] = ["ck_jobs_seed", "ck_jobs_status", "pk_jobs"],
            ["job_stages"] =
            [
                "ck_job_stages_attempt_count",
                "ck_job_stages_out_of_scope_reason",
                "ck_job_stages_reason_needs_failed",
                "ck_job_stages_sequence",
                "ck_job_stages_stage_type",
                "ck_job_stages_status",
                "fk_job_stages_jobs",
                "pk_job_stages",
                "uq_job_stages_job_id_sequence",
            ],
            ["job_events"] =
            [
                "ck_job_events_stage_type",
                "ck_job_events_statuses",
                "fk_job_events_job_stages",
                "fk_job_events_jobs",
                "pk_job_events",
            ],
            ["schema_journal"] = ["ck_schema_journal_sha256", "pk_schema_journal"],
        };

        foreach ((string table, string[] names) in expected)
        {
            IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
                ConnectionString,
                "SELECT conname FROM pg_constraint"
                    + " WHERE conrelid = to_regclass(@table) AND contype IN ('c', 'f', 'p', 'u')",
                ("table", NpgsqlDbType.Text, table));

            Assert.Equal(names, rows.Select(row => row[0]).OrderBy(name => name, StringComparer.Ordinal));
        }
    }
}
