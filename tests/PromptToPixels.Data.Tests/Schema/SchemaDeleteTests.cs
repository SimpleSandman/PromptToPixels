using NpgsqlTypes;

using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Tests what the three foreign keys do when rows are deleted: they refuse, and nothing is removed for them.</summary>
/// <remarks>
/// Interview angle: making deletes explicit. No foreign key names a delete action, so a delete that would leave rows
/// pointing at nothing is refused, and rows are removed in the order entries, stages, job. Each test inserts its own
/// rows and deletes by its own job id, given as a parameter. Every refused delete leaves one error line in the log of
/// the Postgres container, which is expected.
/// </remarks>
public class SchemaDeleteTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves a job that a stage points to cannot be deleted: fk_job_stages_jobs refuses.
    [Fact]
    public async Task DeleteJob_WithStage_IsRefusedByStageForeignKey()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_stages_jobs",
            () => DeleteAsync("DELETE FROM jobs WHERE id = @job_id", jobId));
    }

    // Proves a job that an entry about the job points to cannot be deleted: fk_job_events_jobs refuses.
    [Fact]
    public async Task DeleteJob_WithJobEntry_IsRefusedByJobForeignKey()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await SchemaRow.JobEntry(jobId).InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_events_jobs",
            () => DeleteAsync("DELETE FROM jobs WHERE id = @job_id", jobId));
    }

    // Proves a stage that an entry about the stage points to cannot be deleted: fk_job_events_job_stages refuses.
    [Fact]
    public async Task DeleteStage_WithStageEntry_IsRefusedByEntryForeignKey()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).InsertAsync(ConnectionString);
        await SchemaRow.StageEntry(jobId).InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_events_job_stages",
            () => DeleteAsync("DELETE FROM job_stages WHERE job_id = @job_id", jobId));
    }

    // Proves a job with no stage and no entry is deleted: one row is removed.
    [Fact]
    public async Task DeleteJob_Alone_RemovesOneRow()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);

        int deleted = await DeleteAsync("DELETE FROM jobs WHERE id = @job_id", jobId);

        Assert.Equal(1, deleted);
    }

    // Proves deleting in the order entries, stages, job succeeds, and leaves no row of the job in any of the three
    // tables.
    [Fact]
    public async Task Delete_EntriesStagesThenJob_LeavesNoRows()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).InsertAsync(ConnectionString);
        await SchemaRow.JobEntry(jobId).InsertAsync(ConnectionString);
        await SchemaRow.StageEntry(jobId).InsertAsync(ConnectionString);

        await DeleteAsync("DELETE FROM job_events WHERE job_id = @job_id", jobId);
        await DeleteAsync("DELETE FROM job_stages WHERE job_id = @job_id", jobId);
        await DeleteAsync("DELETE FROM jobs WHERE id = @job_id", jobId);

        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM job_events WHERE job_id = @job_id", jobId));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM job_stages WHERE job_id = @job_id", jobId));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM jobs WHERE id = @job_id", jobId));
    }

    // Runs a delete from a literal with the job id as its one parameter, and returns the number of rows removed.
    private Task<int> DeleteAsync(string sql, Guid jobId)
    {
        return SchemaQuery.ExecuteAsync(ConnectionString, sql, ("job_id", NpgsqlDbType.Uuid, jobId));
    }

    // Runs a count from a literal with the job id as its one parameter.
    private Task<long> CountAsync(string sql, Guid jobId)
    {
        return SchemaQuery.ScalarAsync<long>(ConnectionString, sql, ("job_id", NpgsqlDbType.Uuid, jobId));
    }
}
