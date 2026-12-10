using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

using Npgsql;

using NpgsqlTypes;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests that a writing call of JobRepository stores everything or nothing: an add and a save whose last entry is
/// refused by the database leave no trace of the call, and the job keeps its token and its pending entries.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: all or nothing across several saves. The repository saves the job's rows and then each entry on
/// its own, inside one transaction, so a statement that fails late must undo the ones that went before it. To make a
/// late statement fail on purpose, each test first adds a CHECK constraint, by SQL, that refuses an entry about the job
/// itself. It is added with NOT VALID, so the rows already there are not checked. The constraint lives only in this
/// class's own scratch database, which no other class uses, and each test drops it and adds it again, so the tests do
/// not depend on their order.
/// </para>
/// <para>
/// Only the exception's type and the SQLSTATE of the PostgresException inside are compared, so a failure never prints
/// an exception message.
/// </para>
/// </remarks>
public class JobRepositoryAtomicityTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves an add whose last statement is refused stores nothing: a job with Refine running has two entries, and the
    // second, about the job, breaks the test constraint. The add throws exactly DbUpdateException with a
    // PostgresException of SQLSTATE 23514 inside, no row of the three tables has the job's id, and the job's capture is
    // unchanged, so it still has no token and both pending entries.
    [Fact]
    public async Task AddAsync_LastEntryRefused_StoresNothingAndKeepsJob()
    {
        await RefuseJobEntriesAsync();
        IJobRepository repository = NewRepository();
        Job job = RepositoryStates.Build(StoredJobState.RefineRunning);
        JobCapture before = JobCapture.Of(job);

        DbUpdateException refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => repository.AddAsync(job, TestContext.Current.CancellationToken));

        Assert.Equal(typeof(PostgresException), refusal.InnerException?.GetType());
        Assert.Equal("23514", ((PostgresException)refusal.InnerException!).SqlState);
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM jobs WHERE id = @id", job.Id));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM job_stages WHERE job_id = @id", job.Id));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM job_events WHERE job_id = @id", job.Id));
        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves a save whose last statement is refused stores nothing: a new job is added, which succeeds because it has no
    // entry, then Refine starts and the job is saved. The entry about the job breaks the test constraint. The save
    // throws the same exception, and by SQL the job is still queued, Refine is still pending with no attempt, no entry
    // row exists, and xmin is unchanged. The job's capture is unchanged, so it keeps its token and both entries.
    [Fact]
    public async Task SaveAsync_LastEntryRefused_StoresNothingAndKeepsJob()
    {
        await RefuseJobEntriesAsync();
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        uint xminBefore = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        job.StartStage(StageType.Refine, JobTestData.At(1));
        JobCapture before = JobCapture.Of(job);

        DbUpdateException refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => repository.SaveAsync(job, TestContext.Current.CancellationToken));

        Assert.Equal(typeof(PostgresException), refusal.InnerException?.GetType());
        Assert.Equal("23514", ((PostgresException)refusal.InnerException!).SqlState);
        string[] expectedRow = ["queued", "pending", "0"];
        Assert.Equal(expectedRow, Assert.Single(await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT j.status, s.status, s.attempt_count::text FROM jobs j JOIN job_stages s ON s.job_id = j.id "
                + "WHERE j.id = @id AND s.stage_type = 'refine'",
            ("id", NpgsqlDbType.Uuid, job.Id))));
        Assert.Equal(0L, await CountAsync("SELECT count(*) FROM job_events WHERE job_id = @id", job.Id));
        Assert.Equal(xminBefore, await PersistenceRows.ReadXminAsync(ConnectionString, job.Id));
        Assert.Equal(before, JobCapture.Of(job));
    }

    // Adds, by SQL, the test constraint that refuses an entry about the job itself, after dropping it in case an earlier
    // test of this class added it. NOT VALID leaves the rows already there unchecked.
    private async Task RefuseJobEntriesAsync()
    {
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "ALTER TABLE job_events DROP CONSTRAINT IF EXISTS ck_test_no_job_entries");
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "ALTER TABLE job_events ADD CONSTRAINT ck_test_no_job_entries CHECK (stage_type IS NOT NULL) NOT VALID");
    }

    // A repository on a new counting factory for this class's database, with a clock at the fixed time.
    private IJobRepository NewRepository()
    {
        return new JobRepository(new TestContextFactory(ConnectionString), new FakeTimeProvider(FixedTime.Value));
    }

    // Runs a count from a literal with the job id as its one parameter.
    private Task<long> CountAsync(string sql, Guid jobId)
    {
        return SchemaQuery.ScalarAsync<long>(ConnectionString, sql, ("id", NpgsqlDbType.Uuid, jobId));
    }
}
