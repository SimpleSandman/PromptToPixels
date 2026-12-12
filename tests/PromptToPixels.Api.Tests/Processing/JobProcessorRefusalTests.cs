using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Jobs;
using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests the refusals of JobProcessor: an unknown id, a finished job, a job with a stage running, the constructor's null
/// checks, and a load that throws. A refusal calls no runner and saves nothing.
/// </summary>
/// <remarks>
/// Interview angle: refusals as results, not exceptions. A caller that asks to process a job that is already done, or
/// that another worker holds, gets a plain answer it can log and move past. "Saves nothing" is shown two ways: on the real
/// repository the stored job, token included, is the same before and after, and on a stub the save count is 0, for
/// rebuilt states the job's rules cannot reach.
/// </remarks>
public class JobProcessorRefusalTests(FixedClockAndSeedApiFixture fixture) : IClassFixture<FixedClockAndSeedApiFixture>
{
    // The repository the Development host registers: the real JobRepository on the class's scratch database.
    private IJobRepository Store =>
        fixture.Host(Environments.Development).Services.GetRequiredService<IJobRepository>();

    // Proves an id that no stored job has answers NotFound without calling the runner.
    [Fact]
    public async Task Process_UnknownId_ReturnsNotFound()
    {
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.NotFound, result);
        Assert.Empty(fake.Calls);
    }

    // Proves a stored Succeeded job, a job whose Generate stage failed, and a job flagged on Refine each answer
    // AlreadyFinished, with no runner call and the stored job unchanged, token included.
    [Theory]
    [InlineData(JobScenario.Succeeded)]
    [InlineData(JobScenario.GenerateFailed)]
    [InlineData(JobScenario.RefineFlaggedContentRating)]
    public async Task Process_StoredFinishedJob_ReturnsAlreadyFinishedAndChangesNothing(JobScenario scenario)
    {
        Job job = JobTestData.Arrange(scenario);
        await Store.AddAsync(job, TestContext.Current.CancellationToken);
        JobCapture before = JobCapture.Of(await LoadAsync(job.Id));
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.AlreadyFinished, result);
        Assert.Empty(fake.Calls);
        Assert.Equal(before, JobCapture.Of(await LoadAsync(job.Id)));
    }

    // Proves a stored job with Refine, Generate, or Caption running answers NothingToStart, with no runner call and the
    // stored job unchanged, token included: the running stage belongs to someone else.
    [Theory]
    [InlineData(JobScenario.RefineRunning)]
    [InlineData(JobScenario.GenerateRunning)]
    [InlineData(JobScenario.CaptionRunning)]
    public async Task Process_StoredRunningStage_ReturnsNothingToStartAndChangesNothing(JobScenario scenario)
    {
        Job job = JobTestData.Arrange(scenario);
        await Store.AddAsync(job, TestContext.Current.CancellationToken);
        JobCapture before = JobCapture.Of(await LoadAsync(job.Id));
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.NothingToStart, result);
        Assert.Empty(fake.Calls);
        Assert.Equal(before, JobCapture.Of(await LoadAsync(job.Id)));
    }

    // Proves a rebuilt Cancelled job with every stage pending answers AlreadyFinished, with no runner call and no save.
    // No method sets Cancelled, so the job comes from a snapshot on the stub.
    [Fact]
    public async Task Process_RebuiltCancelledJob_ReturnsAlreadyFinishedWithoutSave()
    {
        Job job = Job.Restore(JobTestData.StoredJob(JobStatus.Cancelled, JobTestData.AllPending()));
        StubJobRepository stub = new(job);
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(stub, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.AlreadyFinished, result);
        Assert.Empty(fake.Calls);
        Assert.Equal(0, stub.SaveCalls);
    }

    // Proves a rebuilt Running job whose three stages each succeeded with one attempt, a state the rules cannot reach,
    // answers NothingToStart with no runner call and no save: the processor compares the status itself and does not
    // treat a job with nothing next as finished unless its status is final.
    [Fact]
    public async Task Process_RebuiltRunningJobWithEveryStageDone_ReturnsNothingToStartWithoutSave()
    {
        StageSnapshot[] stages =
        [
            JobTestData.StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 1),
            JobTestData.StoredStage(StageType.Generate, StageStatus.Succeeded, attemptCount: 1),
            JobTestData.StoredStage(StageType.Caption, StageStatus.Succeeded, attemptCount: 1),
        ];
        Job job = Job.Restore(JobTestData.StoredJob(JobStatus.Running, stages));
        StubJobRepository stub = new(job);
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(stub, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(JobProcessingResult.NothingToStart, result);
        Assert.Empty(fake.Calls);
        Assert.Equal(0, stub.SaveCalls);
    }

    // Proves a null repository, runner, or clock throws ArgumentNullException naming that parameter.
    [Theory]
    [InlineData("repository")]
    [InlineData("runner")]
    [InlineData("timeProvider")]
    public void Constructor_NullArgument_ThrowsNamingIt(string parameterName)
    {
        IJobRepository repository = new StubJobRepository(JobTestData.NewJob());
        FakeStageRunner runner = new(fixture.Clock);
        TimeProvider clock = fixture.Clock;
        Func<JobProcessor> create = parameterName switch
        {
            "repository" => () => new JobProcessor(null!, runner, clock),
            "runner" => () => new JobProcessor(repository, null!, clock),
            "timeProvider" => () => new JobProcessor(repository, runner, null!),
            _ => throw new ArgumentOutOfRangeException(nameof(parameterName), parameterName, "Unknown parameter."),
        };

        Assert.Throws<ArgumentNullException>(parameterName, create);
    }

    // Proves an exception from the load passes through unchanged: the StoredJobException of ThrowingJobRepository comes
    // out as that type, and no runner is called.
    [Fact]
    public async Task Process_LoadThrows_ExceptionPassesThrough()
    {
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(new ThrowingJobRepository(), fake, fixture.Clock);

        await Assert.ThrowsAsync<StoredJobException>(
            () => processor.ProcessAsync(JobTestData.RestoredId, TestContext.Current.CancellationToken));

        Assert.Empty(fake.Calls);
    }

    // Loads a job through the store and asserts that it exists.
    private async Task<Job> LoadAsync(Guid id)
    {
        Job? job = await Store.GetAsync(id, TestContext.Current.CancellationToken);
        Assert.NotNull(job);
        return job;
    }
}
