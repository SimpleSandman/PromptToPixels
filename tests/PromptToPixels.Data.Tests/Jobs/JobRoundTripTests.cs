using Microsoft.Extensions.Time.Testing;

using NpgsqlTypes;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests that a job stored by the repository and loaded with a second call equals the job that was stored: in fifteen
/// states the job's methods can reach, in three runs saved after every single change, with the capture taken before a
/// save, and with times finer than a microsecond.
/// </summary>
/// <remarks>
/// Interview angle: the round trip is the contract. A repository is right when what a second call reads is what the
/// first call stored, so every test compares two JobCapture values, which hold every public value of a job. The fifteen
/// states also pin the stored texts by SQL as literals, so the mapping and the schema agree for every status the job
/// can reach. Cancelled is not among them, because no method of the job sets it; the get and save tests cover it with
/// rows stored by SQL.
/// </remarks>
public class JobRoundTripTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves that in each of fifteen states a job added and loaded with a second call has the same capture as the job
    // after its add, and that by SQL the job status, the three stage statuses, and the reason of each stage are the
    // literal texts of the row. Only Refine can hold a reason, so Generate and Caption always store none.
    [Theory]
    [InlineData(StoredJobState.New, "queued", "pending", "pending", "pending", null)]
    [InlineData(StoredJobState.RefineRunning, "running", "running", "pending", "pending", null)]
    [InlineData(StoredJobState.RefineSucceeded, "running", "succeeded", "pending", "pending", null)]
    [InlineData(StoredJobState.RefineSkippedOnRequest, "running", "skipped", "pending", "pending", null)]
    [InlineData(StoredJobState.GenerateRunning, "running", "succeeded", "running", "pending", null)]
    [InlineData(StoredJobState.GenerateSucceeded, "running", "succeeded", "succeeded", "pending", null)]
    [InlineData(StoredJobState.CaptionRunning, "running", "succeeded", "succeeded", "running", null)]
    [InlineData(StoredJobState.AllSucceeded, "succeeded", "succeeded", "succeeded", "succeeded", null)]
    [InlineData(StoredJobState.RefinePendingAfterFailure, "running", "pending", "pending", "pending", null)]
    [InlineData(StoredJobState.RefineSkippedAfterFailures, "running", "skipped", "pending", "pending", null)]
    [InlineData(StoredJobState.GenerateFailed, "failed", "succeeded", "failed", "pending", null)]
    [InlineData(StoredJobState.FlaggedContentRating, "failed", "failed", "pending", "pending", "content_rating")]
    [InlineData(StoredJobState.FlaggedRealPerson, "failed", "failed", "pending", "pending", "real_person")]
    [InlineData(StoredJobState.CaptionSkippedOnRequest, "succeeded", "succeeded", "succeeded", "skipped", null)]
    [InlineData(StoredJobState.CaptionSkippedAfterFailures, "succeeded", "succeeded", "succeeded", "skipped", null)]
    public async Task AddThenGet_EveryState_GivesEqualCaptureAndStoredTexts(
        StoredJobState state,
        string jobStatus,
        string refine,
        string generate,
        string caption,
        string? refineReason)
    {
        IJobRepository repository = NewRepository();
        Job job = RepositoryStates.Build(state);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        JobCapture expected = JobCapture.Of(job);

        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(expected, JobCapture.Of(loaded));
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT j.status, s.status, coalesce(s.out_of_scope_reason, 'NULL') FROM jobs j "
                + "JOIN job_stages s ON s.job_id = j.id WHERE j.id = @id ORDER BY s.sequence",
            ("id", NpgsqlDbType.Uuid, job.Id));
        string[] expectedRows =
        [
            jobStatus + "|" + refine + "|" + (refineReason ?? "NULL"),
            jobStatus + "|" + generate + "|NULL",
            jobStatus + "|" + caption + "|NULL",
        ];
        Assert.Equal(expectedRows, rows.Select(static row => string.Join("|", row)));
    }

    // Proves three whole runs survive a save after every single change: the job is added, and after each change the test
    // saves it, loads it with a second call, compares the two captures, and makes the next change on the loaded job. The
    // runs are one where every stage succeeds, one where Generate fails twice, and one that is flagged.
    [Theory]
    [InlineData("EveryStageSucceeds")]
    [InlineData("GenerateFailsTwice")]
    [InlineData("Flagged")]
    public async Task SaveAfterEveryChange_WholeRun_EachReloadEqualsSaved(string run)
    {
        IJobRepository repository = NewRepository();
        Job current = JobTestData.NewJob();
        await repository.AddAsync(current, TestContext.Current.CancellationToken);
        Action<Job>[] steps = Steps(run);
        Assert.NotEmpty(steps);

        foreach (Action<Job> step in steps)
        {
            step(current);
            await repository.SaveAsync(current, TestContext.Current.CancellationToken);
            JobCapture saved = JobCapture.Of(current);

            Job? loaded = await repository.GetAsync(current.Id, TestContext.Current.CancellationToken);

            Assert.NotNull(loaded);
            Assert.Equal(saved, JobCapture.Of(loaded));
            current = loaded;
        }
    }

    // Proves a save changes nothing on the job but its token and its entry list: the capture taken just before the save,
    // with only the token replaced by the reloaded job's and the entries emptied, equals the capture of the job a second
    // call loads.
    [Fact]
    public async Task SaveThenGet_CaptureBeforeSave_DiffersInTokenAndEntriesOnly()
    {
        IJobRepository repository = NewRepository();
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        job.StartStage(StageType.Refine, JobTestData.At(1));
        job.SucceedStage(StageType.Refine, JobTestData.At(2));
        JobCapture before = JobCapture.Of(job);

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);
        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        JobCapture expected = before with
        {
            ConcurrencyToken = loaded.ConcurrencyToken,
            PendingEvents = JobCapture.NoEntries,
        };
        Assert.Equal(expected, JobCapture.Of(loaded));
    }

    // Proves times with a seventh digit, passed in through the job's methods, make no difference to the round trip: the
    // job cuts them as they come in, so the job a second call loads equals the saved one exactly.
    [Fact]
    public async Task SaveThenGet_TimesWithSeventhDigit_ReloadEqualsSaved()
    {
        IJobRepository repository = NewRepository();
        Job job = Job.Create(
            JobTestData.Prompt,
            JobTestData.Seed,
            JobTestData.WorkflowName,
            JobTestData.CreatedAt.AddTicks(1_234_567));
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        job.StartStage(StageType.Refine, JobTestData.At(1).AddTicks(7_654_321));
        job.SucceedStage(StageType.Refine, JobTestData.At(2).AddTicks(1_111_119));

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);
        JobCapture saved = JobCapture.Of(job);
        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(saved, JobCapture.Of(loaded));
    }

    // The changes of one named run, in order, each at a time JobTestData.At gives. An unknown name throws.
    private static Action<Job>[] Steps(string run)
    {
        switch (run)
        {
            case "EveryStageSucceeds":
                return
                [
                    static job => job.StartStage(StageType.Refine, JobTestData.At(1)),
                    static job => job.SucceedStage(StageType.Refine, JobTestData.At(2)),
                    static job => job.StartStage(StageType.Generate, JobTestData.At(3)),
                    static job => job.SucceedStage(StageType.Generate, JobTestData.At(4)),
                    static job => job.StartStage(StageType.Caption, JobTestData.At(5)),
                    static job => job.SucceedStage(StageType.Caption, JobTestData.At(6)),
                ];
            case "GenerateFailsTwice":
                return
                [
                    static job => job.StartStage(StageType.Refine, JobTestData.At(1)),
                    static job => job.SucceedStage(StageType.Refine, JobTestData.At(2)),
                    static job => job.StartStage(StageType.Generate, JobTestData.At(3)),
                    static job => job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(4)),
                    static job => job.StartStage(StageType.Generate, JobTestData.At(5)),
                    static job => job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(6)),
                ];
            case "Flagged":
                return
                [
                    static job => job.StartStage(StageType.Refine, JobTestData.At(1)),
                    static job => job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, JobTestData.At(2)),
                ];
            default:
                throw new ArgumentOutOfRangeException(nameof(run), run, "Unknown run.");
        }
    }

    // A repository on a new counting factory for the fixture's database, with a clock at the fixed time.
    private IJobRepository NewRepository()
    {
        return new JobRepository(new TestContextFactory(ConnectionString), new FakeTimeProvider(FixedTime.Value));
    }
}
