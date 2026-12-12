using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests JobProcessor against a second writer on the same stored job: a race lost at the start save, before any work,
/// and a race lost at the outcome save, after the work.
/// </summary>
/// <remarks>
/// Interview angle: the start save claims the job. Each save goes through the repository's concurrency token, so when
/// another writer changed the job first, the save throws and stores nothing. Losing at the start means no work is done at
/// all. Losing at the outcome means the work is done but not recorded, and the stage stays as the start save left it. The
/// second writer is imitated through the store itself: a load hook for the first race, and a step's callback for the
/// second.
/// </remarks>
public class JobProcessorRaceTests(FixedClockAndSeedApiFixture fixture) : IClassFixture<FixedClockAndSeedApiFixture>
{
    // The repository the Development host registers: the real JobRepository on the class's scratch database.
    private IJobRepository Store =>
        fixture.Host(Environments.Development).Services.GetRequiredService<IJobRepository>();

    // Proves that when another writer starts Refine between the processor's load and its start save, the start save
    // throws JobConcurrencyException, the runner is never called, and the stored job is exactly what the other writer
    // saved: Refine running with one attempt.
    [Fact]
    public async Task Process_LostRaceAtStartSave_ThrowsWithoutCall()
    {
        Job job = JobTestData.NewJob();
        await Store.AddAsync(job, TestContext.Current.CancellationToken);
        Job? otherWriter = null;
        LoadHookJobRepository hook = new(Store, async _ =>
        {
            Job copy = (await Store.GetAsync(job.Id, TestContext.Current.CancellationToken))!;
            copy.StartStage(StageType.Refine, fixture.Clock.GetUtcNow());
            await Store.SaveAsync(copy, TestContext.Current.CancellationToken);
            otherWriter = copy;
        });
        FakeStageRunner fake = new(fixture.Clock);
        JobProcessor processor = new(hook, fake, fixture.Clock);

        await Assert.ThrowsAsync<JobConcurrencyException>(
            () => processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken));

        Job stored = await LoadAsync(job.Id);
        JobStage refine = stored.Stages.Single(stage => stage.Type == StageType.Refine);
        Assert.Empty(fake.Calls);
        Assert.NotNull(otherWriter);
        Assert.Equal(JobCapture.Of(otherWriter), JobCapture.Of(stored));
        Assert.Equal(StageStatus.Running, refine.Status);
        Assert.Equal(1, refine.AttemptCount);
    }

    // Proves that when another writer saves the job while Refine runs, which moves the token without changing a value,
    // the outcome save throws JobConcurrencyException after one runner call, and Refine is still stored as Running.
    [Fact]
    public async Task Process_LostRaceAtOutcomeSave_ThrowsAfterOneCall()
    {
        Job job = JobTestData.NewJob();
        await Store.AddAsync(job, TestContext.Current.CancellationToken);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep
        {
            During = async request =>
            {
                Job? otherWriter = await Store.GetAsync(request.JobId, TestContext.Current.CancellationToken);
                await Store.SaveAsync(otherWriter!, TestContext.Current.CancellationToken);
            },
        });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await Assert.ThrowsAsync<JobConcurrencyException>(
            () => processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken));

        Job stored = await LoadAsync(job.Id);
        Assert.Single(fake.Calls);
        Assert.Equal(StageStatus.Running, stored.Stages.Single(stage => stage.Type == StageType.Refine).Status);
    }

    // Loads a job through the store and asserts that it exists.
    private async Task<Job> LoadAsync(Guid id)
    {
        Job? job = await Store.GetAsync(id, TestContext.Current.CancellationToken);
        Assert.NotNull(job);
        return job;
    }
}
