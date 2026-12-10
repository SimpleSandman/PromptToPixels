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
/// Tests JobRepository.GetAsync against the local Postgres: null for an unknown id, no entries on a loaded job, the
/// row's xmin as the token, rows stored by SQL read back as a job, stage rows in any order, and rows that cannot be a
/// job.
/// </summary>
/// <remarks>
/// Interview angle: a load is a rebuild, not a copy of memory. Three tests store their rows by SQL with SchemaRow, so
/// the repository reads values that no context ever held, among them a cancelled job, which no method of the job can
/// produce. Rows that cannot be a job come back as one exception of this project, with the cause inside, instead of a
/// half-built job.
/// </remarks>
public class JobRepositoryGetTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves GetAsync returns null for an id that no job has.
    [Fact]
    public async Task GetAsync_UnknownId_ReturnsNull()
    {
        IJobRepository repository = NewRepository();

        Job? loaded = await repository.GetAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Null(loaded);
    }

    // Proves GetAsync loads no entries: a job with three stored entry rows comes back, from a second call, with an empty
    // list of pending entries.
    [Fact]
    public async Task GetAsync_JobWithStoredEntries_HasNoPendingEntries()
    {
        IJobRepository repository = NewRepository();
        Job job = RepositoryStates.Build(StoredJobState.RefineSucceeded);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        long storedEntries = await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM job_events WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, job.Id));

        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(3L, storedEntries);
        Assert.NotNull(loaded);
        Assert.Empty(loaded.PendingEvents);
    }

    // Proves the loaded job carries the job row's xmin, read by SQL, as its token.
    [Fact]
    public async Task GetAsync_StoredJob_CarriesRowXminAsToken()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        uint xmin = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.NotNull(loaded);
        Assert.Equal(new ConcurrencyToken(xmin), loaded.ConcurrencyToken);
    }

    // Proves rows stored by SQL with the status cancelled and a requested_by value come back as a cancelled job with
    // that value, the values of the test row, and three pending stages, and that nothing is next on it.
    [Fact]
    public async Task GetAsync_CancelledRowsStoredBySql_GivesCancelledJobWithRequester()
    {
        IJobRepository repository = NewRepository();
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).With("status", "cancelled").With("requested_by", "test-requester")
            .InsertAsync(ConnectionString);
        await InsertStageAsync(jobId, "refine", 1);
        await InsertStageAsync(jobId, "generate", 2);
        await InsertStageAsync(jobId, "caption", 3);

        Job? loaded = await repository.GetAsync(jobId, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(jobId, loaded.Id);
        Assert.Equal(JobStatus.Cancelled, loaded.Status);
        Assert.Equal("test-requester", loaded.RequestedBy);
        Assert.Equal("a lighthouse on a cliff at sunset", loaded.OriginalPrompt);
        Assert.Equal(42L, loaded.Seed);
        Assert.Equal(FixedTime.Value, loaded.CreatedAt);
        Assert.Null(loaded.NextStage);
        Assert.All(loaded.Stages, static stage => Assert.Equal(StageStatus.Pending, stage.Status));
    }

    // Proves stage rows inserted by SQL in the order caption, generate, refine come back in the order Refine,
    // Generate, Caption.
    [Fact]
    public async Task GetAsync_StageRowsInsertedInReverse_GivesSequenceOrder()
    {
        IJobRepository repository = NewRepository();
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await InsertStageAsync(jobId, "caption", 3);
        await InsertStageAsync(jobId, "generate", 2);
        await InsertStageAsync(jobId, "refine", 1);

        Job? loaded = await repository.GetAsync(jobId, TestContext.Current.CancellationToken);

        StageType[] expected = [StageType.Refine, StageType.Generate, StageType.Caption];
        Assert.NotNull(loaded);
        Assert.Equal(expected, loaded.Stages.Select(static stage => stage.Type));
    }

    // Proves a job stored by SQL with only two stage rows is refused with StoredJobException, with the job's id and the
    // ArgumentException of Restore inside.
    [Fact]
    public async Task GetAsync_TwoStageRowsOnly_ThrowsStoredJobException()
    {
        IJobRepository repository = NewRepository();
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        await InsertStageAsync(jobId, "refine", 1);
        await InsertStageAsync(jobId, "generate", 2);

        StoredJobException exception = await Assert.ThrowsAsync<StoredJobException>(
            () => repository.GetAsync(jobId, TestContext.Current.CancellationToken));

        Assert.Equal(jobId, exception.JobId);
        Assert.Equal(typeof(ArgumentException), exception.InnerException?.GetType());
    }

    // A repository on a new counting factory for the fixture's database, with a clock at the fixed time.
    private IJobRepository NewRepository()
    {
        return new JobRepository(new TestContextFactory(ConnectionString), new FakeTimeProvider(FixedTime.Value));
    }

    // Inserts the valid stage row of the test data by SQL, with the given type and sequence.
    private Task<int> InsertStageAsync(Guid jobId, string stageType, int sequence)
    {
        return SchemaRow.Stage(jobId).With("stage_type", stageType).With("sequence", sequence)
            .InsertAsync(ConnectionString);
    }
}
