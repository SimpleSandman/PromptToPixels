using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests PersistenceRows, the helper of the persistence tests: the values of the entities it builds, that a job stored
/// through it is in the database, and that its two SQL helpers read and move a row's xmin.
/// </summary>
/// <remarks>
/// Interview angle: testing the test helpers before trusting them. Every persistence test starts from these entities
/// and checks its result with these SQL helpers. A wrong value in the job, a stage left out, or a read of xmin that
/// returned a stale or constant value would make other tests pass or fail for the wrong reason. So the values are
/// compared with literals, the store is counted by SQL, and the touch is shown to move xmin while two reads in a row
/// do not.
/// </remarks>
public class PersistenceRowsTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves NewJob returns the listed job with exactly three stages, refine 1, generate 2, and caption 3, each pending
    // with no attempt and every optional value null, and that NewJobWithoutStages returns the same job with no stage.
    // No database is asked.
    [Fact]
    public void NewJob_Values_AreTheListedJobAndThreeStages()
    {
        Guid jobId = Guid.NewGuid();

        Job job = PersistenceRows.NewJob(jobId);
        Job jobWithoutStages = PersistenceRows.NewJobWithoutStages(jobId);

        AssertListedJob(jobId, job);
        AssertListedJob(jobId, jobWithoutStages);
        Assert.Empty(jobWithoutStages.JobStages);

        JobStage[] stages = job.JobStages.ToArray();
        Assert.Equal(3, stages.Length);
        AssertPendingStage(jobId, "refine", 1, stages[0]);
        AssertPendingStage(jobId, "generate", 2, stages[1]);
        AssertPendingStage(jobId, "caption", 3, stages[2]);
    }

    // Proves a job from NewJob, stored with StoreJobAsync through a context from CreateContext, is in the database: one
    // jobs row and three job_stages rows for its id, counted by SQL.
    [Fact]
    public async Task NewJob_SavedThroughCreateContext_IsStoredWithThreeStages()
    {
        Guid jobId = Guid.NewGuid();

        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);

        Assert.Equal(1L, await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId)));
        Assert.Equal(3L, await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM job_stages WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, jobId)));
    }

    // Proves ReadXminAsync gives the same value twice in a row, TouchJobBySqlAsync changes one row and ReadXminAsync then
    // gives another value, and TouchJobBySqlAsync changes no row for an id that no job has. The job is inserted by SQL,
    // so EF Core plays no part.
    [Fact]
    public async Task TouchJobBySqlAsync_StoredJob_ChangesReadXmin()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);

        uint first = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        uint second = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        int touched = await PersistenceRows.TouchJobBySqlAsync(ConnectionString, jobId);
        uint afterTouch = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        int touchedNone = await PersistenceRows.TouchJobBySqlAsync(ConnectionString, Guid.NewGuid());

        Assert.Equal(first, second);
        Assert.Equal(1, touched);
        Assert.NotEqual(first, afterTouch);
        Assert.Equal(0, touchedNone);
    }

    // Asserts the listed job values: the id, queued, the prompt, the seed, the workflow name, both times at the fixed
    // time in UTC, and RequestedBy, CompletedAt, and Xmin left empty.
    private static void AssertListedJob(Guid jobId, Job job)
    {
        Assert.Equal(jobId, job.Id);
        Assert.Equal("queued", job.Status);
        Assert.Equal("a lighthouse on a cliff at sunset", job.OriginalPrompt);
        Assert.Equal(42L, job.Seed);
        Assert.Equal("text-to-image", job.WorkflowName);
        Assert.Null(job.RequestedBy);
        Assert.Equal(FixedTime.Value.UtcDateTime, job.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, job.CreatedAt.Kind);
        Assert.Equal(FixedTime.Value.UtcDateTime, job.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, job.UpdatedAt.Kind);
        Assert.Null(job.CompletedAt);
        Assert.Equal(0u, job.Xmin);
    }

    // Asserts a pending stage of the job with the given type and sequence, no attempt, and every optional value null.
    private static void AssertPendingStage(Guid jobId, string stageType, int sequence, JobStage stage)
    {
        Assert.Equal(jobId, stage.JobId);
        Assert.Equal(stageType, stage.StageType);
        Assert.Equal(sequence, stage.Sequence);
        Assert.Equal("pending", stage.Status);
        Assert.Equal(0, stage.AttemptCount);
        Assert.Null(stage.LastError);
        Assert.Null(stage.OutOfScopeReason);
        Assert.Null(stage.StartedAt);
        Assert.Null(stage.CompletedAt);
        Assert.Null(stage.Engine);
        Assert.Null(stage.EngineVersion);
        Assert.Null(stage.ModelName);
        Assert.Null(stage.Input);
        Assert.Null(stage.Output);
        Assert.Null(stage.Metrics);
    }
}
