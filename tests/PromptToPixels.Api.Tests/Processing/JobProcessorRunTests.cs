using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;
using StoredJobEvent = PromptToPixels.Data.Persistence.JobEvent;
using StoredJobStage = PromptToPixels.Data.Persistence.JobStage;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests JobProcessor runs on the real repository with a scripted runner: a clean run, the stage times, retries, skips,
/// a failed job, flags, the worst case, the stored error text, resumed jobs, the stored state while a stage runs, the
/// stored entries and stage rows, one load, and one clock read for each call into the job.
/// </summary>
/// <remarks>
/// Interview angle: the processor holds no rule of its own, so every expected state here is the job's rule seen from
/// the outside, through the real store. The fake clock moves only by the scripted durations, so each stored time is
/// named exactly, cut to whole microseconds as the store keeps it. The tests of this class share the fixture's clock and
/// run one after another, so each test reads the clock at its own start.
/// </remarks>
public class JobProcessorRunTests(FixedClockAndSeedApiFixture fixture) : IClassFixture<FixedClockAndSeedApiFixture>
{
    // The character with code zero, built from its number so this file stays ASCII.
    private const char Nul = (char)0;

    // The repository the Development host registers: the real JobRepository on the class's scratch database.
    private IJobRepository Store =>
        fixture.Host(Environments.Development).Services.GetRequiredService<IJobRepository>();

    // Proves a clean run answers Finished, stores the job as Succeeded, and calls the runner once for each stage in
    // order, each with attempt 1 and the job's id, prompt, seed, and workflow name.
    [Fact]
    public async Task Process_CleanRun_SucceedsWithOneCallPerStage()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(JobStatus.Succeeded, (await LoadAsync(job.Id)).Status);
        StageRunRequest[] expected =
        [
            Request(job.Id, StageType.Refine, 1),
            Request(job.Id, StageType.Generate, 1),
            Request(job.Id, StageType.Caption, 1),
        ];
        Assert.Equal(expected, fake.Calls);
    }

    // Proves each stage starts at the clock's time before its scripted duration and ends at the time after it, so the
    // next stage starts where the last one ended, and that the job ends when Caption ends.
    [Fact]
    public async Task Process_ScriptedDurations_StageTimesFollowTheClock()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        DateTimeOffset start = fixture.Clock.GetUtcNow();
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep { Duration = TimeSpan.FromMilliseconds(1_500) });
        fake.Script(StageType.Generate, new FakeStep { Duration = TimeSpan.FromMilliseconds(16_857) });
        fake.Script(StageType.Caption, new FakeStep { Duration = TimeSpan.FromMilliseconds(4_250) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        DateTimeOffset refineEnd = start.AddMilliseconds(1_500);
        DateTimeOffset generateEnd = refineEnd.AddMilliseconds(16_857);
        DateTimeOffset captionEnd = generateEnd.AddMilliseconds(4_250);
        Assert.Equal(Cut(start), StageOf(stored, StageType.Refine).StartedAt);
        Assert.Equal(Cut(refineEnd), StageOf(stored, StageType.Refine).CompletedAt);
        Assert.Equal(Cut(refineEnd), StageOf(stored, StageType.Generate).StartedAt);
        Assert.Equal(Cut(generateEnd), StageOf(stored, StageType.Generate).CompletedAt);
        Assert.Equal(Cut(generateEnd), StageOf(stored, StageType.Caption).StartedAt);
        Assert.Equal(Cut(captionEnd), StageOf(stored, StageType.Caption).CompletedAt);
        Assert.Equal(Cut(captionEnd), stored.CompletedAt);
    }

    // Proves a Refine that fails once runs again: the calls show Refine attempts 1 and 2, then Generate and Caption, and
    // the job succeeds.
    [Fact]
    public async Task Process_RefineFailsOnce_RunsItAgainAndSucceeds()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, Fails());
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(
            [(StageType.Refine, 1), (StageType.Refine, 2), (StageType.Generate, 1), (StageType.Caption, 1)],
            CallsOf(fake));
        Assert.Equal(JobStatus.Succeeded, (await LoadAsync(job.Id)).Status);
    }

    // Proves a Refine that fails on both attempts is skipped, Generate is still called, and the job succeeds.
    [Fact]
    public async Task Process_RefineFailsTwice_SkipsRefineAndSucceeds()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, Fails(), Fails());
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(StageStatus.Skipped, StageOf(stored, StageType.Refine).Status);
        Assert.Contains(fake.Calls, call => call.Stage == StageType.Generate);
        Assert.Equal(JobStatus.Succeeded, stored.Status);
    }

    // Proves a Generate that fails on both attempts fails the job, and that Caption is never called.
    [Fact]
    public async Task Process_GenerateFailsTwice_FailsJobWithoutCaption()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, Fails(), Fails());
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(JobStatus.Failed, (await LoadAsync(job.Id)).Status);
        Assert.DoesNotContain(fake.Calls, call => call.Stage == StageType.Caption);
    }

    // Proves a Caption that fails on both attempts is skipped, and the job succeeds.
    [Fact]
    public async Task Process_CaptionFailsTwice_SkipsCaptionAndSucceeds()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Caption, Fails(), Fails());
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(StageStatus.Skipped, StageOf(stored, StageType.Caption).Status);
        Assert.Equal(JobStatus.Succeeded, stored.Status);
    }

    // Proves a flag on Refine fails the job, with the reason on the Refine stage, after one runner call only: a flag is
    // never retried. One row for each reason.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating)]
    [InlineData(OutOfScopeReason.RealPerson)]
    public async Task Process_RefineFlagged_FailsJobAfterOneCall(OutOfScopeReason reason)
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep { Outcome = new StageFlagged(reason) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        JobStage refine = StageOf(stored, StageType.Refine);
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(JobStatus.Failed, stored.Status);
        Assert.Equal(StageStatus.Failed, refine.Status);
        Assert.Equal(reason, refine.OutOfScopeReason);
        Assert.Single(fake.Calls);
    }

    // Proves the worst case makes six calls and no more: Refine fails twice, Generate fails once and then succeeds, and
    // Caption fails twice, so the job still succeeds with Refine and Caption skipped.
    [Fact]
    public async Task Process_WorstCase_MakesSixCallsAndNoMore()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, Fails(), Fails());
        fake.Script(StageType.Generate, Fails());
        fake.Script(StageType.Caption, Fails(), Fails());
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                (StageType.Refine, 1),
                (StageType.Refine, 2),
                (StageType.Generate, 1),
                (StageType.Generate, 2),
                (StageType.Caption, 1),
                (StageType.Caption, 2),
            ],
            CallsOf(fake));
        Assert.Equal(JobStatus.Succeeded, (await LoadAsync(job.Id)).Status);
    }

    // Proves a failed outcome's text is stored as Generate's last error: an ordinary text unchanged, and a text of 1,200
    // characters with the character of code zero at index 5 cleaned to 1,000 characters with a question mark there.
    [Theory]
    [InlineData("Ordinary")]
    [InlineData("LongWithNullCharacter")]
    public async Task Process_FailedOutcome_StoresCleanedLastError(string caseName)
    {
        (string error, string expected) = caseName switch
        {
            "Ordinary" => (JobTestData.Error, JobTestData.Error),
            "LongWithNullCharacter" => (
                new string('e', 5) + Nul + new string('e', 1194),
                new string('e', 5) + "?" + new string('e', 994)),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(
            StageType.Generate,
            new FakeStep { Outcome = new StageFailed(error) },
            new FakeStep { Outcome = new StageFailed(error) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(expected, StageOf(await LoadAsync(job.Id), StageType.Generate).LastError);
    }

    // Proves a stored job whose Refine succeeded is resumed at Generate, attempt 1, and that Refine is not run again.
    [Fact]
    public async Task Process_StoredRefineSucceeded_ResumesAtGenerate()
    {
        Job job = await StoreNewAsync(JobTestData.Arrange(JobScenario.RefineSucceeded));
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal([(StageType.Generate, 1), (StageType.Caption, 1)], CallsOf(fake));
    }

    // Proves a stored job whose Refine failed once is resumed at Refine, attempt 2: the stored attempt count carries the
    // first attempt over to this run.
    [Fact]
    public async Task Process_StoredRefineFailedOnce_ResumesAtRefineAttemptTwo()
    {
        Job arranged = JobTestData.NewJob();
        arranged.StartStage(StageType.Refine, JobTestData.At(1));
        arranged.FailStage(StageType.Refine, JobTestData.Error, JobTestData.At(2));
        Job job = await StoreNewAsync(arranged);
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal([(StageType.Refine, 2), (StageType.Generate, 1), (StageType.Caption, 1)], CallsOf(fake));
    }

    // Proves that while a stage runs, the stored job shows that stage Running with its start time and attempt 1, the
    // job Running, and the stage before it Succeeded with its end time. For Refine, which has no stage before it,
    // Generate is still Pending. The start save is what makes this visible.
    [Theory]
    [InlineData(StageType.Refine)]
    [InlineData(StageType.Generate)]
    [InlineData(StageType.Caption)]
    public async Task Process_WhileStageRuns_StoredJobShowsItRunning(StageType stage)
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        DateTimeOffset start = fixture.Clock.GetUtcNow();
        DateTimeOffset refineEnd = start.AddMilliseconds(1_500);
        DateTimeOffset generateEnd = refineEnd.AddMilliseconds(16_857);
        Job? seen = null;
        Func<StageRunRequest, Task> load = async request =>
        {
            seen = await Store.GetAsync(request.JobId, TestContext.Current.CancellationToken);
        };
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep
        {
            Duration = TimeSpan.FromMilliseconds(1_500),
            During = stage == StageType.Refine ? load : null,
        });
        fake.Script(StageType.Generate, new FakeStep
        {
            Duration = TimeSpan.FromMilliseconds(16_857),
            During = stage == StageType.Generate ? load : null,
        });
        fake.Script(StageType.Caption, new FakeStep { During = stage == StageType.Caption ? load : null });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(seen);
        JobStage running = StageOf(seen, stage);
        Assert.Equal(JobStatus.Running, seen.Status);
        Assert.Equal(StageStatus.Running, running.Status);
        Assert.Equal(1, running.AttemptCount);
        switch (stage)
        {
            case StageType.Refine:
                Assert.Equal(Cut(start), running.StartedAt);
                Assert.Equal(StageStatus.Pending, StageOf(seen, StageType.Generate).Status);
                break;
            case StageType.Generate:
                Assert.Equal(Cut(refineEnd), running.StartedAt);
                Assert.Equal(StageStatus.Succeeded, StageOf(seen, StageType.Refine).Status);
                Assert.Equal(Cut(refineEnd), StageOf(seen, StageType.Refine).CompletedAt);
                break;
            case StageType.Caption:
                Assert.Equal(Cut(generateEnd), running.StartedAt);
                Assert.Equal(StageStatus.Succeeded, StageOf(seen, StageType.Generate).Status);
                Assert.Equal(Cut(generateEnd), StageOf(seen, StageType.Generate).CompletedAt);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown stage.");
        }
    }

    // Proves a clean run stores eight entries in the order the job recorded them, each with its stage type (none for an
    // entry about the job), its from and to statuses, and its message, read through the host's context factory.
    [Fact]
    public async Task Process_CleanRun_StoresEightEntriesInOrder()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        JobProcessor processor = new(Store, new FakeStageRunner(fixture.Clock), fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext context = await NewContextAsync();
        List<StoredJobEvent> rows = await context.JobEvents
            .Where(row => row.JobId == job.Id)
            .OrderBy(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        (string? StageType, string FromStatus, string ToStatus, string Message)[] expected =
        [
            ("refine", "pending", "running", "Attempt 1 of 2 started."),
            (null, "queued", "running", "Work on the job began."),
            ("refine", "running", "succeeded", "The stage succeeded."),
            ("generate", "pending", "running", "Attempt 1 of 2 started."),
            ("generate", "running", "succeeded", "The stage succeeded."),
            ("caption", "pending", "running", "Attempt 1 of 2 started."),
            ("caption", "running", "succeeded", "The stage succeeded."),
            (null, "running", "succeeded", "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, rows.Select(static row => (row.StageType, row.FromStatus, row.ToStatus, row.Message)));
    }

    // Proves that after a clean run the six payload columns of all three stage rows are empty: the processor stores no
    // stage payload, read through the host's context factory.
    [Fact]
    public async Task Process_CleanRun_LeavesPayloadColumnsEmpty()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        JobProcessor processor = new(Store, new FakeStageRunner(fixture.Clock), fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext context = await NewContextAsync();
        List<StoredJobStage> rows = await context.JobStages
            .Where(row => row.JobId == job.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, static row =>
        {
            Assert.Null(row.Engine);
            Assert.Null(row.EngineVersion);
            Assert.Null(row.ModelName);
            Assert.Null(row.Input);
            Assert.Null(row.Output);
            Assert.Null(row.Metrics);
        });
    }

    // Proves a clean run loads the job once: every later step works on that copy and the token each save gives it.
    [Fact]
    public async Task Process_CleanRun_LoadsJobOnce()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        LoadHookJobRepository hook = new(Store, static _ => Task.CompletedTask);
        JobProcessor processor = new(hook, new FakeStageRunner(fixture.Clock), fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(1, hook.LoadCount);
    }

    // Proves the processor reads its clock once for each call into the job: on a clock of its own that moves one second
    // at every read, the six stage times of a clean run are each one second after the one before, and the job ends when
    // Caption ends. Only the gaps are compared, so the test does not depend on which side of the advance a read returns.
    [Fact]
    public async Task Process_ClockAdvancingAtEachRead_StageTimesOneSecondApart()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeTimeProvider processorClock = new(JobTestData.At(100)) { AutoAdvanceAmount = TimeSpan.FromSeconds(1) };
        JobProcessor processor = new(Store, new FakeStageRunner(fixture.Clock), processorClock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        JobStage refine = StageOf(stored, StageType.Refine);
        JobStage generate = StageOf(stored, StageType.Generate);
        JobStage caption = StageOf(stored, StageType.Caption);
        DateTimeOffset?[] times =
        [
            refine.StartedAt,
            refine.CompletedAt,
            generate.StartedAt,
            generate.CompletedAt,
            caption.StartedAt,
            caption.CompletedAt,
        ];
        TimeSpan?[] gaps = [.. times.Skip(1).Zip(times, static (later, earlier) => later - earlier)];
        TimeSpan?[] expectedGaps = [.. Enumerable.Repeat<TimeSpan?>(TimeSpan.FromSeconds(1), 5)];
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(expectedGaps, gaps);
        Assert.Equal(caption.CompletedAt, stored.CompletedAt);
    }

    // The expected request of one call: the ordinary job's values with the given id, stage, and attempt.
    private static StageRunRequest Request(Guid jobId, StageType stage, int attempt)
    {
        return new StageRunRequest
        {
            JobId = jobId,
            Stage = stage,
            Attempt = attempt,
            OriginalPrompt = JobTestData.Prompt,
            Seed = JobTestData.Seed,
            WorkflowName = JobTestData.WorkflowName,
        };
    }

    // A step that fails with the ordinary error text.
    private static FakeStep Fails()
    {
        return new FakeStep { Outcome = new StageFailed(JobTestData.Error) };
    }

    // The stage and attempt of every call, in call order.
    private static IEnumerable<(StageType Stage, int Attempt)> CallsOf(FakeStageRunner fake)
    {
        return fake.Calls.Select(static call => (call.Stage, call.Attempt));
    }

    // The job's stage of a type.
    private static JobStage StageOf(Job job, StageType type)
    {
        return job.Stages.Single(stage => stage.Type == type);
    }

    // A time cut to whole microseconds at offset zero, as the store keeps it.
    private static DateTimeOffset Cut(DateTimeOffset time)
    {
        long ticks = time.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
    }

    // Stores a new job through the store and returns it.
    private async Task<Job> StoreNewAsync(Job job)
    {
        await Store.AddAsync(job, TestContext.Current.CancellationToken);
        return job;
    }

    // Loads a job through the store and asserts that it exists.
    private async Task<Job> LoadAsync(Guid id)
    {
        Job? job = await Store.GetAsync(id, TestContext.Current.CancellationToken);
        Assert.NotNull(job);
        return job;
    }

    // A new context from the Development host's own context factory, as ApiFixture.CountJobsAsync reaches it.
    private async Task<PromptToPixelsDbContext> NewContextAsync()
    {
        IDbContextFactory<PromptToPixelsDbContext> factory = fixture.Host(Environments.Development).Services
            .GetRequiredService<IDbContextFactory<PromptToPixelsDbContext>>();
        return await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
    }
}
