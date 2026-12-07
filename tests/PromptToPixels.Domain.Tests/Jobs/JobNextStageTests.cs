using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.NextStage: the first pending stage in sequence order, and null while a stage runs or once the job is
/// terminal.
/// </summary>
/// <remarks>
/// Interview angle: one derived value that the state machine checks against. StartStage and SkipStage accept only the
/// stage NextStage names, so the rule "one stage at a time, in order" lives in a single property instead of being
/// repeated in each method. The tests walk the order one step at a time and cover each reason for null.
/// </remarks>
public class JobNextStageTests
{
    // Proves a new job starts with Refine, the first stage in the order.
    [Fact]
    public void NextStage_NewJob_IsRefine()
    {
        Assert.Equal(StageType.Refine, NewJob().NextStage);
    }

    // Proves nothing is next while Refine runs, so no second stage can start beside it.
    [Fact]
    public void NextStage_RefineRunning_IsNull()
    {
        Assert.Null(Arrange(JobScenario.RefineRunning).NextStage);
    }

    // Proves Generate is next once Refine succeeded.
    [Fact]
    public void NextStage_RefineSucceeded_IsGenerate()
    {
        Assert.Equal(StageType.Generate, Arrange(JobScenario.RefineSucceeded).NextStage);
    }

    // Proves Generate is next once Refine was skipped without an attempt.
    [Fact]
    public void NextStage_RefineSkippedWithoutAttempt_IsGenerate()
    {
        Assert.Equal(StageType.Generate, Arrange(JobScenario.RefineSkipped).NextStage);
    }

    // Proves a Refine that failed once and went back to pending is next again, ahead of Generate.
    [Fact]
    public void NextStage_RefineFailedOnce_IsRefineAgain()
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, Error, At(2));

        Assert.Equal(StageType.Refine, job.NextStage);
    }

    // Proves nothing is next while Generate runs, though Caption is still pending.
    [Fact]
    public void NextStage_GenerateRunning_IsNull()
    {
        Assert.Null(Arrange(JobScenario.GenerateRunning).NextStage);
    }

    // Proves Caption is next once Generate succeeded.
    [Fact]
    public void NextStage_GenerateSucceeded_IsCaption()
    {
        Assert.Equal(StageType.Caption, Arrange(JobScenario.GenerateSucceeded).NextStage);
    }

    // Proves a terminal job has no next stage even with every stage pending, so the status alone stops the job. The jobs
    // are rebuilt, because no sequence of calls ends a job with three pending stages.
    [Theory]
    [InlineData(JobStatus.Succeeded)]
    [InlineData(JobStatus.Failed)]
    [InlineData(JobStatus.Cancelled)]
    public void NextStage_TerminalRestoredJob_IsNull(JobStatus status)
    {
        Job job = Job.Restore(StoredJob(status, AllPending()));

        Assert.Null(job.NextStage);
    }
}
