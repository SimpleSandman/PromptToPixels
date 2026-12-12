using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests JobProcessor when the runner misbehaves: exceptions that count as failed attempts, their cleaned messages, a
/// cancellation of the runner's own against one the caller asked for, a missing outcome, an unknown outcome type, and a
/// flag the job refuses.
/// </summary>
/// <remarks>
/// Interview angle: where the line between "the stage failed" and "stop everything" sits. An exception from the runner
/// is a failure the runner could not report, so it becomes a failed attempt and the job's retry rules apply. A broken
/// contract, or a cancellation the caller asked for, must not become a retry, so it passes through and leaves the stage
/// stored as Running, exactly as the start save left it.
/// </remarks>
public class JobProcessorRunnerFaultTests(FixedClockAndSeedApiFixture fixture)
    : IClassFixture<FixedClockAndSeedApiFixture>
{
    // The character with code zero, built from its number so this file stays ASCII.
    private const char Nul = (char)0;

    // The repository the Development host registers: the real JobRepository on the class's scratch database.
    private IJobRepository Store =>
        fixture.Host(Environments.Development).Services.GetRequiredService<IJobRepository>();

    // Proves a runner that throws on both Refine attempts makes two failed attempts: Refine is skipped with the
    // exception's message as its last error, and the job goes on to Generate and Caption and succeeds.
    [Fact]
    public async Task Process_RunnerThrowsOnBothRefineAttempts_SkipsRefineAndGoesOn()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, Throws(JobTestData.Error), Throws(JobTestData.Error));
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        JobStage refine = StageOf(stored, StageType.Refine);
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(StageStatus.Skipped, refine.Status);
        Assert.Equal(2, refine.AttemptCount);
        Assert.Equal(JobTestData.Error, refine.LastError);
        Assert.Equal(JobStatus.Succeeded, stored.Status);
        Assert.Equal(
            [(StageType.Refine, 1), (StageType.Refine, 2), (StageType.Generate, 1), (StageType.Caption, 1)],
            fake.Calls.Select(static call => (call.Stage, call.Attempt)));
    }

    // Proves a runner that throws on both Generate attempts fails the job with the message as Generate's last error.
    // Each throwing step takes 2,000 ms, and Generate's stored end is exactly 2,000 ms after its stored start, which
    // shows the processor reads the clock after the runner threw, not before the call.
    [Fact]
    public async Task Process_RunnerThrowsOnBothGenerateAttempts_FailsJob()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(
            StageType.Generate,
            Throws(JobTestData.Error) with { Duration = TimeSpan.FromMilliseconds(2_000) },
            Throws(JobTestData.Error) with { Duration = TimeSpan.FromMilliseconds(2_000) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Job stored = await LoadAsync(job.Id);
        JobStage generate = StageOf(stored, StageType.Generate);
        Assert.Equal(JobStatus.Failed, stored.Status);
        Assert.Equal(StageStatus.Failed, generate.Status);
        Assert.Equal(JobTestData.Error, generate.LastError);
        Assert.Equal(TimeSpan.FromMilliseconds(2_000), generate.CompletedAt - generate.StartedAt);
    }

    // Proves an exception whose message is empty, or three spaces, stores the fixed text as the last error. The test
    // first shows that the exception's message is exactly the text it was made with.
    [Theory]
    [InlineData("Empty")]
    [InlineData("ThreeSpaces")]
    public async Task Process_ExceptionWithBlankMessage_StoresNoText(string caseName)
    {
        string message = caseName switch
        {
            "Empty" => "",
            "ThreeSpaces" => "   ",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        FakeStep first = Throws(message);
        FakeStep second = Throws(message);
        Assert.Equal(message, first.Exception!.Message);
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, first, second);
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(StageErrorText.NoText, StageOf(await LoadAsync(job.Id), StageType.Generate).LastError);
    }

    // Proves a message of 1,200 characters with the character of code zero at index 5 is cleaned before it is stored:
    // 1,000 characters with a question mark at index 5.
    [Fact]
    public async Task Process_LongMessageWithNullCharacter_StoresCleanedText()
    {
        string message = new string('e', 5) + Nul + new string('e', 1194);
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, Throws(message), Throws(message));
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(
            new string('e', 5) + "?" + new string('e', 994),
            StageOf(await LoadAsync(job.Id), StageType.Generate).LastError);
    }

    // Proves an OperationCanceledException from the runner counts as a failed attempt while the processor's own token
    // is not cancelled: Generate runs a second attempt and succeeds, with the exception's message as its last error.
    [Fact]
    public async Task Process_RunnerCancelsWhileTokenIsNot_CountsAsFailedAttempt()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, new FakeStep { Exception = new OperationCanceledException(JobTestData.Error) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        JobProcessingResult result = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        JobStage generate = StageOf(await LoadAsync(job.Id), StageType.Generate);
        Assert.Equal(JobProcessingResult.Finished, result);
        Assert.Equal(2, generate.AttemptCount);
        Assert.Equal(StageStatus.Succeeded, generate.Status);
        Assert.Equal(JobTestData.Error, generate.LastError);
    }

    // Proves a cancellation the caller asked for passes through: the token is cancelled inside Generate's callback, the
    // call throws exactly OperationCanceledException, Generate stays stored as Running, and a second call answers
    // NothingToStart without calling the runner again.
    [Fact]
    public async Task Process_TokenCancelledDuringRun_PassesThroughAndLeavesStageRunning()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        using CancellationTokenSource cancellation =
            CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, new FakeStep
        {
            During = _ =>
            {
                cancellation.Cancel();
                return Task.CompletedTask;
            },
        });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => processor.ProcessAsync(job.Id, cancellation.Token));
        Job stored = await LoadAsync(job.Id);
        JobProcessingResult second = await processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(StageStatus.Running, StageOf(stored, StageType.Generate).Status);
        Assert.Equal(JobProcessingResult.NothingToStart, second);
        Assert.Equal(2, fake.Calls.Count);
    }

    // Proves a runner that returns nothing stops the processor with InvalidOperationException and its fixed message, and
    // that the stored job, token included, is still exactly what the start save of Generate stored.
    [Fact]
    public async Task Process_RunnerReturnsNothing_ThrowsAndKeepsStartSave()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        Job? atStart = null;
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, new FakeStep
        {
            Outcome = null,
            During = async request =>
            {
                atStart = await Store.GetAsync(request.JobId, TestContext.Current.CancellationToken);
            },
        });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken));

        Assert.Equal("The stage runner returned no outcome.", thrown.Message);
        Assert.NotNull(atStart);
        Assert.Equal(StageStatus.Running, StageOf(atStart, StageType.Generate).Status);
        Assert.Equal(JobCapture.Of(atStart), JobCapture.Of(await LoadAsync(job.Id)));
    }

    // Proves a runner that returns an outcome type the processor does not know stops the processor with
    // InvalidOperationException and its fixed message, and that the stored job is still what the start save stored.
    [Fact]
    public async Task Process_RunnerReturnsUnknownOutcome_ThrowsAndKeepsStartSave()
    {
        Job job = await StoreNewAsync(JobTestData.NewJob());
        Job? atStart = null;
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, new FakeStep
        {
            Outcome = new UnknownOutcome(),
            During = async request =>
            {
                atStart = await Store.GetAsync(request.JobId, TestContext.Current.CancellationToken);
            },
        });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken));

        Assert.Equal("The stage runner returned an outcome of an unknown type.", thrown.Message);
        Assert.NotNull(atStart);
        Assert.Equal(StageStatus.Running, StageOf(atStart, StageType.Generate).Status);
        Assert.Equal(JobCapture.Of(atStart), JobCapture.Of(await LoadAsync(job.Id)));
    }

    // Proves a flag for Generate, or for Caption, makes the job's own InvalidOperationException pass through, with the
    // same message the job gives when a test flags that stage directly, and leaves that stage stored as Running.
    [Theory]
    [InlineData(StageType.Generate)]
    [InlineData(StageType.Caption)]
    public async Task Process_FlagForStageOtherThanRefine_JobRefusalPassesThrough(StageType stage)
    {
        JobScenario running = stage switch
        {
            StageType.Generate => JobScenario.GenerateRunning,
            StageType.Caption => JobScenario.CaptionRunning,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown stage."),
        };
        Job probe = JobTestData.Arrange(running);
        InvalidOperationException expected = Assert.Throws<InvalidOperationException>(
            () => probe.FlagStage(stage, OutOfScopeReason.ContentRating, JobTestData.At(10)));
        Job job = await StoreNewAsync(JobTestData.NewJob());
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(stage, new FakeStep { Outcome = new StageFlagged(OutOfScopeReason.ContentRating) });
        JobProcessor processor = new(Store, fake, fixture.Clock);

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessAsync(job.Id, TestContext.Current.CancellationToken));

        Assert.Equal(expected.Message, thrown.Message);
        Assert.Equal(StageStatus.Running, StageOf(await LoadAsync(job.Id), stage).Status);
    }

    // A step that throws an InvalidOperationException with the given message, a new object on every call of this method.
    private static FakeStep Throws(string message)
    {
        return new FakeStep { Exception = new InvalidOperationException(message) };
    }

    // The job's stage of a type.
    private static JobStage StageOf(Job job, StageType type)
    {
        return job.Stages.Single(stage => stage.Type == type);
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

    // An outcome type the processor does not know: it derives from the open base record in this test assembly.
    private sealed record UnknownOutcome : StageOutcome;
}
