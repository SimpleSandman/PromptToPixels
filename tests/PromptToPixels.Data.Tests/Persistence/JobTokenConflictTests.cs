using Microsoft.EntityFrameworkCore;

using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests conflicts on the job row: a save with an out-of-date token, saves that change only stage rows, a save that
/// fails as a whole, a fresh load after a conflict, an entity attached without loading, a replaced original value of
/// the token, and a save for a job whose rows are gone.
/// </summary>
/// <remarks>
/// Interview angle: what optimistic concurrency guards, and what it does not. The token sits on the job row only, so
/// two contexts that change different stage rows never meet it, while a save that also updates the job row is refused
/// as a whole when another save came first. Each test uses two or three contexts on one job, the way two workers would,
/// and checks the stored values by SQL afterward, so a refused save is shown to have stored nothing. One test records
/// what a replaced original value does. Microsoft's Razor Pages tutorial for EF Core describes that step for a SQL
/// Server rowversion token, and no page read for this project describes it for the xmin token through Npgsql.
/// </remarks>
public class JobTokenConflictTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves a context whose token is out of date cannot update the job row: two contexts load the same job, the first
    // saves the status running, the second's save of failed throws DbUpdateConcurrencyException, and the stored status
    // is running.
    [Fact]
    public async Task SaveChanges_StaleToken_ThrowsConcurrencyException()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext first = PersistenceRows.CreateContext(ConnectionString);
        await using PromptToPixelsDbContext second = PersistenceRows.CreateContext(ConnectionString);
        Job firstJob = await LoadJobAsync(first, jobId);
        Job secondJob = await LoadJobAsync(second, jobId);

        firstJob.Status = "running";
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        secondJob.Status = "failed";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => second.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("running", await StoredJobStatusAsync(jobId));
    }

    // Proves the token does not see a save that changes only stage rows: two contexts load the job with its stages, the
    // first saves the refine stage as running, the second saves the generate stage as running, no exception is thrown,
    // both stage values are stored, and the job row's xmin is the value from before.
    [Fact]
    public async Task SaveChanges_StageOnlyChangesFromTwoContexts_BothStored()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext first = PersistenceRows.CreateContext(ConnectionString);
        await using PromptToPixelsDbContext second = PersistenceRows.CreateContext(ConnectionString);
        Job firstJob = await LoadJobWithStagesAsync(first, jobId);
        Job secondJob = await LoadJobWithStagesAsync(second, jobId);

        StageOf(firstJob, "refine").Status = "running";
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        StageOf(secondJob, "generate").Status = "running";
        await second.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("running", await StoredStageStatusAsync(jobId, "refine"));
        Assert.Equal("running", await StoredStageStatusAsync(jobId, "generate"));
        Assert.Equal(before, await PersistenceRows.ReadXminAsync(ConnectionString, jobId));
    }

    // Proves that when each save also updates the job row, the second of two saves that changed different stages fails
    // as a whole: each context marks the job's UpdatedAt as modified before it saves, the first save succeeds, the
    // second throws DbUpdateConcurrencyException, and the generate stage is still pending while refine is running.
    [Fact]
    public async Task SaveChanges_JobRowMarkedInBothSaves_SecondFailsWhole()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext first = PersistenceRows.CreateContext(ConnectionString);
        await using PromptToPixelsDbContext second = PersistenceRows.CreateContext(ConnectionString);
        Job firstJob = await LoadJobWithStagesAsync(first, jobId);
        Job secondJob = await LoadJobWithStagesAsync(second, jobId);

        StageOf(firstJob, "refine").Status = "running";
        first.Entry(firstJob).Property(job => job.UpdatedAt).IsModified = true;
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        StageOf(secondJob, "generate").Status = "running";
        second.Entry(secondJob).Property(job => job.UpdatedAt).IsModified = true;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => second.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("pending", await StoredStageStatusAsync(jobId, "generate"));
        Assert.Equal("running", await StoredStageStatusAsync(jobId, "refine"));
    }

    // Proves that after a conflict like the one above, a third context that loads the job again can save: its status
    // failed is stored with no exception.
    [Fact]
    public async Task SaveChanges_FreshLoadAfterConflict_Succeeds()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext first = PersistenceRows.CreateContext(ConnectionString);
        await using PromptToPixelsDbContext second = PersistenceRows.CreateContext(ConnectionString);
        Job firstJob = await LoadJobAsync(first, jobId);
        Job secondJob = await LoadJobAsync(second, jobId);
        firstJob.Status = "running";
        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        secondJob.Status = "failed";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => second.SaveChangesAsync(TestContext.Current.CancellationToken));

        await using PromptToPixelsDbContext third = PersistenceRows.CreateContext(ConnectionString);
        Job thirdJob = await LoadJobAsync(third, jobId);
        thirdJob.Status = "failed";
        await third.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("failed", await StoredJobStatusAsync(jobId));
    }

    // Proves an entity that this context never loaded takes its token from the value it had when it was attached: a job
    // with the id of a stored job and the xmin read before the row was touched by SQL is attached, its status is set to
    // running, the save throws DbUpdateConcurrencyException, and the stored status is still queued.
    [Fact]
    public async Task SaveChanges_AttachedWithStaleXmin_ThrowsConcurrencyException()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        uint beforeTouch = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await PersistenceRows.TouchJobBySqlAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.Xmin = beforeTouch;

        context.Jobs.Attach(job);
        job.Status = "running";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("queued", await StoredJobStatusAsync(jobId));
    }

    // Proves the same attach with the xmin read after the touch succeeds: the stored status is running, and the
    // entity's Xmin equals the row's new xmin read by SQL.
    [Fact]
    public async Task SaveChanges_AttachedWithCurrentXmin_Succeeds()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await PersistenceRows.TouchJobBySqlAsync(ConnectionString, jobId);
        uint afterTouch = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.Xmin = afterTouch;

        context.Jobs.Attach(job);
        job.Status = "running";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("running", await StoredJobStatusAsync(jobId));
        Assert.Equal(await PersistenceRows.ReadXminAsync(ConnectionString, jobId), job.Xmin);
    }

    // Proves what a replaced original value of the token does on a loaded entity. The job is loaded after a touch by
    // SQL, so the context holds the current value, and the token's original value is then set to the value read before
    // the touch. Observed on 2026-12-05 with EF Core 10.0.15, Npgsql 10.0.4, and PostgreSQL 18, and not documented for
    // the xmin token through Npgsql: the save threw DbUpdateConcurrencyException and the stored status stayed queued, so
    // the update compared the row with the replaced original value. The other possible results, an
    // InvalidOperationException with the status still queued, or a save with no exception that stores running, were not
    // seen.
    [Fact]
    public async Task SaveChanges_OriginalXminReplacedWithStale_ThrowsConcurrencyException()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        uint beforeTouch = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await PersistenceRows.TouchJobBySqlAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);

        context.Entry(job).Property(entity => entity.Xmin).OriginalValue = beforeTouch;
        job.Status = "running";
        Exception? caught = await Record.ExceptionAsync(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Only the type is compared, so a failure prints type names and never an exception message.
        Assert.Equal(typeof(DbUpdateConcurrencyException), caught?.GetType());
        Assert.Equal("queued", await StoredJobStatusAsync(jobId));
    }

    // Proves a save for a job whose rows are gone throws DbUpdateConcurrencyException: a context loads the job, its rows
    // are deleted by SQL in the order entries, stages, job, and the context saves the status running. The update matches
    // no row, and EF Core's documentation says that such an update throws this exception.
    [Fact]
    public async Task SaveChanges_RowsDeletedBySql_ThrowsConcurrencyException()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "DELETE FROM job_events WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "DELETE FROM job_stages WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "DELETE FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));

        job.Status = "running";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    // Loads the job with the given id, without its stages.
    private static Task<Job> LoadJobAsync(PromptToPixelsDbContext context, Guid jobId)
    {
        return context.Jobs.SingleAsync(job => job.Id == jobId, TestContext.Current.CancellationToken);
    }

    // Loads the job with the given id and its three stages.
    private static Task<Job> LoadJobWithStagesAsync(PromptToPixelsDbContext context, Guid jobId)
    {
        return context.Jobs
            .Include(job => job.JobStages)
            .SingleAsync(job => job.Id == jobId, TestContext.Current.CancellationToken);
    }

    // Returns the loaded stage of the given type, compared by ordinal.
    private static JobStage StageOf(Job job, string stageType)
    {
        return job.JobStages.Single(stage => string.Equals(stage.StageType, stageType, StringComparison.Ordinal));
    }

    // Reads the stored status of the job by SQL, on a connection of its own.
    private Task<string> StoredJobStatusAsync(Guid jobId)
    {
        return SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT status FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // Reads the stored status of one stage of the job by SQL, on a connection of its own.
    private Task<string> StoredStageStatusAsync(Guid jobId, string stageType)
    {
        return SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT status FROM job_stages WHERE job_id = @id AND stage_type = @stage",
            ("id", NpgsqlDbType.Uuid, jobId),
            ("stage", NpgsqlDbType.Text, stageType));
    }
}
