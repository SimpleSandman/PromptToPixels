using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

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
/// Tests the conflicts of JobRepository.SaveAsync against the local Postgres: a save after another copy saved first,
/// two copies that change different stages, a fresh load after a conflict, a job row touched by SQL, rows deleted by
/// SQL, and a stage row deleted by SQL.
/// </summary>
/// <remarks>
/// Interview angle: optimistic concurrency at the level of the aggregate. Each test adds its job through the repository
/// and then works on copies loaded with GetAsync, the way two workers would. A save that lost a race throws the domain's
/// JobConcurrencyException, stores nothing, and leaves its job as it was, so the caller can load again and decide. Rows
/// that are not one job any more throw StoredJobException instead. Stored values are checked by SQL afterward, so a
/// refused save is shown to have stored nothing.
/// </remarks>
public class JobRepositoryConflictTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves a save of an out-of-date copy is refused as a whole: two copies are loaded, the first starts Refine and
    // saves, and the second, which skipped Refine, throws JobConcurrencyException with the job id and a
    // DbUpdateConcurrencyException inside. By SQL the stored values are the first copy's, no entry of the second is
    // stored, and the second copy still has its old token and its pending entries.
    [Fact]
    public async Task SaveAsync_OtherCopySavedFirst_ThrowsConcurrencyAndStoresNothing()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        Job? first = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Job? second = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        Assert.NotNull(second);
        first.StartStage(StageType.Refine, JobTestData.At(1));
        await repository.SaveAsync(first, TestContext.Current.CancellationToken);
        second.SkipStage(StageType.Refine, JobTestData.At(2));
        JobCapture secondBefore = JobCapture.Of(second);

        JobConcurrencyException conflict = await Assert.ThrowsAsync<JobConcurrencyException>(
            () => repository.SaveAsync(second, TestContext.Current.CancellationToken));

        Assert.Equal(job.Id, conflict.JobId);
        Assert.Equal(typeof(DbUpdateConcurrencyException), conflict.InnerException?.GetType());
        Assert.Equal("running", await JobStatusAsync(job.Id));
        Assert.Equal("running", await StageStatusAsync(job.Id, "refine"));
        Assert.Equal(2L, await CountAsync("SELECT count(*) FROM job_events WHERE job_id = @id", job.Id));
        Assert.Equal(
            0L,
            await CountAsync("SELECT count(*) FROM job_events WHERE job_id = @id AND to_status = 'skipped'", job.Id));
        Assert.Equal(secondBefore, JobCapture.Of(second));
    }

    // Proves two copies that change different stages still meet the token, because every save updates the job row. The
    // stored job is set by SQL to a state only stored rows can give, Refine and Generate both running. The first copy
    // succeeds Refine and saves. The second succeeds Generate, and its save throws JobConcurrencyException as a whole:
    // by SQL Generate is still running, and Refine holds the first copy's value.
    [Fact]
    public async Task SaveAsync_OtherCopyChangedAnotherStage_FailsWhole()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "UPDATE jobs SET status = 'running' WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, job.Id));
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "UPDATE job_stages SET status = 'running', attempt_count = 1, started_at = @at "
                + "WHERE job_id = @id AND stage_type IN ('refine', 'generate')",
            ("at", NpgsqlDbType.TimestampTz, JobTestData.At(1)),
            ("id", NpgsqlDbType.Uuid, job.Id));
        Job? first = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Job? second = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        Assert.NotNull(second);
        first.SucceedStage(StageType.Refine, JobTestData.At(10));
        await repository.SaveAsync(first, TestContext.Current.CancellationToken);
        second.SucceedStage(StageType.Generate, JobTestData.At(11));

        JobConcurrencyException conflict = await Assert.ThrowsAsync<JobConcurrencyException>(
            () => repository.SaveAsync(second, TestContext.Current.CancellationToken));

        Assert.Equal(job.Id, conflict.JobId);
        Assert.Equal(typeof(DbUpdateConcurrencyException), conflict.InnerException?.GetType());
        Assert.Equal("running", await StageStatusAsync(job.Id, "generate"));
        Assert.Equal("succeeded", await StageStatusAsync(job.Id, "refine"));
    }

    // Proves a conflict is not final: the added job saves with no change, which moves xmin, so a copy loaded before that
    // save fails when it starts Refine. A fresh copy loaded afterwards makes the same change and saves, and by SQL Refine
    // is running and the fresh copy's token equals xmin.
    [Fact]
    public async Task SaveAsync_FreshLoadAfterConflict_Succeeds()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        Job? stale = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(stale);
        await repository.SaveAsync(job, TestContext.Current.CancellationToken);
        stale.StartStage(StageType.Refine, JobTestData.At(1));
        await Assert.ThrowsAsync<JobConcurrencyException>(
            () => repository.SaveAsync(stale, TestContext.Current.CancellationToken));

        Job? fresh = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(fresh);
        fresh.StartStage(StageType.Refine, JobTestData.At(1));
        await repository.SaveAsync(fresh, TestContext.Current.CancellationToken);

        Assert.Equal("running", await StageStatusAsync(job.Id, "refine"));
        uint xmin = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.Equal(new ConcurrencyToken(xmin), fresh.ConcurrencyToken);
    }

    // Proves a job row touched by SQL between the load and the save makes the save throw JobConcurrencyException with a
    // DbUpdateConcurrencyException inside, and Refine is still pending by SQL.
    [Fact]
    public async Task SaveAsync_RowTouchedBySqlAfterLoad_ThrowsConcurrency()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        Job? copy = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(copy);
        await PersistenceRows.TouchJobBySqlAsync(ConnectionString, job.Id);
        copy.StartStage(StageType.Refine, JobTestData.At(1));

        JobConcurrencyException conflict = await Assert.ThrowsAsync<JobConcurrencyException>(
            () => repository.SaveAsync(copy, TestContext.Current.CancellationToken));

        Assert.Equal(job.Id, conflict.JobId);
        Assert.Equal(typeof(DbUpdateConcurrencyException), conflict.InnerException?.GetType());
        Assert.Equal("pending", await StageStatusAsync(job.Id, "refine"));
    }

    // Proves a save of a job whose rows were deleted by SQL, in the order entries, stages, job, throws
    // JobConcurrencyException with the job id and no inner exception, and leaves the job as it was.
    [Fact]
    public async Task SaveAsync_RowsDeletedBySql_ThrowsConcurrencyAndKeepsJob()
    {
        IJobRepository repository = NewRepository();
        Job job = RepositoryStates.Build(StoredJobState.RefineRunning);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        Job? copy = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(copy);
        await ExecuteAsync("DELETE FROM job_events WHERE job_id = @id", job.Id);
        await ExecuteAsync("DELETE FROM job_stages WHERE job_id = @id", job.Id);
        await ExecuteAsync("DELETE FROM jobs WHERE id = @id", job.Id);
        copy.SucceedStage(StageType.Refine, JobTestData.At(2));
        JobCapture before = JobCapture.Of(copy);

        JobConcurrencyException conflict = await Assert.ThrowsAsync<JobConcurrencyException>(
            () => repository.SaveAsync(copy, TestContext.Current.CancellationToken));

        Assert.Equal(job.Id, conflict.JobId);
        Assert.Null(conflict.InnerException);
        Assert.Equal(before, JobCapture.Of(copy));
    }

    // Proves a save of a job whose caption stage row was deleted by SQL, after that stage's entries, throws
    // StoredJobException with the job id and an InvalidOperationException inside, and leaves the job as it was.
    [Fact]
    public async Task SaveAsync_StageRowDeletedBySql_ThrowsStoredJobException()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        Job? copy = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(copy);
        await ExecuteAsync("DELETE FROM job_events WHERE job_id = @id AND stage_type = 'caption'", job.Id);
        await ExecuteAsync("DELETE FROM job_stages WHERE job_id = @id AND stage_type = 'caption'", job.Id);
        copy.StartStage(StageType.Refine, JobTestData.At(1));
        JobCapture before = JobCapture.Of(copy);

        StoredJobException unreadable = await Assert.ThrowsAsync<StoredJobException>(
            () => repository.SaveAsync(copy, TestContext.Current.CancellationToken));

        Assert.Equal(job.Id, unreadable.JobId);
        Assert.Equal(typeof(InvalidOperationException), unreadable.InnerException?.GetType());
        Assert.Equal(before, JobCapture.Of(copy));
    }

    // A repository on a new counting factory for the fixture's database, with a clock at the fixed time.
    private IJobRepository NewRepository()
    {
        return new JobRepository(new TestContextFactory(ConnectionString), new FakeTimeProvider(FixedTime.Value));
    }

    // Reads the stored status of the job by SQL.
    private Task<string> JobStatusAsync(Guid jobId)
    {
        return SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT status FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // Reads the stored status of one stage of the job by SQL.
    private Task<string> StageStatusAsync(Guid jobId, string stageType)
    {
        return SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT status FROM job_stages WHERE job_id = @id AND stage_type = @stage",
            ("id", NpgsqlDbType.Uuid, jobId),
            ("stage", NpgsqlDbType.Text, stageType));
    }

    // Runs a count from a literal with the job id as its one parameter.
    private Task<long> CountAsync(string sql, Guid jobId)
    {
        return SchemaQuery.ScalarAsync<long>(ConnectionString, sql, ("id", NpgsqlDbType.Uuid, jobId));
    }

    // Runs a statement from a literal with the job id as its one parameter.
    private Task<int> ExecuteAsync(string sql, Guid jobId)
    {
        return SchemaQuery.ExecuteAsync(ConnectionString, sql, ("id", NpgsqlDbType.Uuid, jobId));
    }
}
