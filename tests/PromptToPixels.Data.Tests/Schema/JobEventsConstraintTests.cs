using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests every constraint of the table job_events by inserting entries: the two kinds of entry and their statuses, the
/// stage type, both foreign keys, the required columns, the identity column, and what the database leaves to the
/// application.
/// </summary>
/// <remarks>
/// Interview angle: one table, two kinds of row. An entry with no stage type is about the job and holds job statuses,
/// and any other entry is about a stage and holds stage statuses. Each test inserts its own job, and its stage when the
/// entry is about one, so a refused entry breaks exactly one constraint. One row shows that a stage type outside the
/// list is reported by its check before the foreign key is looked at. Every refused row leaves one error line in the
/// log of the Postgres container, which is expected.
/// </remarks>
public class JobEventsConstraintTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves an entry about the job is accepted.
    [Fact]
    public async Task Insert_EntryAboutJob_IsAccepted()
    {
        Guid jobId = await InsertJobAsync();

        Assert.Equal(1, await SchemaRow.JobEntry(jobId).InsertAsync(ConnectionString));
    }

    // Proves an entry about a stage is accepted when the stage exists.
    [Fact]
    public async Task Insert_EntryAboutStage_IsAccepted()
    {
        Guid jobId = await InsertJobAndStageAsync();

        Assert.Equal(1, await SchemaRow.StageEntry(jobId).InsertAsync(ConnectionString));
    }

    // Proves an entry about the job with a status that only a stage has is refused by ck_job_events_statuses, in either
    // status column.
    [Theory]
    [InlineData("from_status", "pending")]
    [InlineData("to_status", "skipped")]
    public async Task Insert_JobEntryWithStageStatus_IsRefusedByStatusesCheck(string column, string status)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.JobEntry(jobId).With(column, status);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_events_statuses",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves an entry about a stage with a status that only a job has is refused by ck_job_events_statuses, in either
    // status column.
    [Theory]
    [InlineData("from_status", "queued")]
    [InlineData("to_status", "cancelled")]
    public async Task Insert_StageEntryWithJobStatus_IsRefusedByStatusesCheck(string column, string status)
    {
        Guid jobId = await InsertJobAndStageAsync();
        SchemaRow row = SchemaRow.StageEntry(jobId).With(column, status);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_events_statuses",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves a stage type outside the list is refused by ck_job_events_stage_type. No stage of that type can exist, so
    // the row also has no stage row for the foreign key, and the check is what the server reports.
    [Fact]
    public async Task Insert_StageTypeOutsideList_IsRefusedByStageTypeCheckFirst()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.StageEntry(jobId).With("stage_type", "upscale");

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_events_stage_type",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves an entry about the refine stage of a job that has no stage row is refused by fk_job_events_job_stages.
    [Fact]
    public async Task Insert_StageMissing_IsRefusedByStageForeignKey()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.StageEntry(jobId);

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_events_job_stages",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves an entry about a job that does not exist is refused by fk_job_events_jobs. No job is inserted.
    [Fact]
    public async Task Insert_JobMissing_IsRefusedByJobForeignKey()
    {
        SchemaRow row = SchemaRow.JobEntry(Guid.NewGuid());

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_events_jobs",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the five required columns refuses NULL, with the server naming the column.
    [Theory]
    [InlineData("job_id")]
    [InlineData("from_status")]
    [InlineData("to_status")]
    [InlineData("occurred_at")]
    [InlineData("message")]
    public async Task Insert_RequiredColumnNull_IsRefusedNamingColumn(string column)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.JobEntry(jobId).With(column, null);

        await SchemaAssert.RefusedForColumnAsync(column, () => row.InsertAsync(ConnectionString));
    }

    // Proves an insert that names the column id and gives it a value is refused with 428C9, generated_always, so no
    // insert can supply an id.
    [Fact]
    public async Task Insert_IdSupplied_IsRefusedAsGeneratedAlways()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.JobEntry(jobId).With("id", 1L);

        await SchemaAssert.RefusedWithCodeAsync("428C9", () => row.InsertAsync(ConnectionString));
    }

    // Proves two entries inserted one after the other get ids from the database, the second higher than the first.
    [Fact]
    public async Task Insert_TwoEntries_SecondIdIsHigher()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.JobEntry(jobId);

        long first = await row.InsertReturningIdAsync(ConnectionString);
        long second = await row.InsertReturningIdAsync(ConnectionString);

        bool secondIsHigher = second > first;
        Assert.True(secondIsHigher);
    }

    // Proves the database does not require the two statuses of an entry to differ.
    [Fact]
    public async Task Insert_EqualStatuses_IsAccepted()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.JobEntry(jobId).With("from_status", "running").With("to_status", "running");

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }

    // Inserts the valid job of the test data with a new id, and returns the id.
    private async Task<Guid> InsertJobAsync()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        return jobId;
    }

    // Inserts the valid job and its valid refine stage, and returns the job's id.
    private async Task<Guid> InsertJobAndStageAsync()
    {
        Guid jobId = await InsertJobAsync();
        await SchemaRow.Stage(jobId).InsertAsync(ConnectionString);
        return jobId;
    }
}
