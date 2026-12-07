using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.StartStage: what a start changes on the stage and the job, the entries it records, and every start it
/// refuses.
/// </summary>
/// <remarks>
/// Interview angle: a guarded transition that records itself. A start is allowed only for the stage NextStage names,
/// it changes the stage and maybe the job, and it records one entry per status change, stage first. Every refused start
/// is checked with a full capture before and after, so "throws and changes nothing" is one equality check.
/// </remarks>
public class JobStartStageTests
{
    // Proves the first start runs Refine with one attempt and its start time, moves the job to Running, and records two
    // entries, the stage's before the job's.
    [Fact]
    public void StartStage_FirstStart_RunsRefineAndJob()
    {
        Job job = NewJob();

        job.StartStage(StageType.Refine, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Running, refine.Status);
        Assert.Equal(1, refine.AttemptCount);
        Assert.Equal(At(10), refine.StartedAt);
        Assert.Equal(JobStatus.Running, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 1 of 2 started."),
            new JobStatusChanged(JobStatus.Queued, JobStatus.Running, At(10), "Work on the job began."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves starting Generate on a running job changes only the stage: one entry, and the job status stays Running.
    [Fact]
    public void StartStage_GenerateAfterRefineSucceeded_AddsOnlyTheStageEntry()
    {
        Job job = Arrange(JobScenario.RefineSucceeded);
        int before = job.PendingEvents.Count;

        job.StartStage(StageType.Generate, At(10));

        JobStage generate = job.Stages[1];
        Assert.Equal(StageStatus.Running, generate.Status);
        Assert.Equal(1, generate.AttemptCount);
        Assert.Equal(At(10), generate.StartedAt);
        Assert.Equal(JobStatus.Running, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 1 of 2 started."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a second attempt counts 2, replaces the first start time, keeps the error text of the first attempt, and
    // says "Attempt 2 of 2".
    [Fact]
    public void StartStage_SecondAttempt_CountsTwoAndKeepsLastError()
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, Error, At(2));
        int before = job.PendingEvents.Count;

        job.StartStage(StageType.Refine, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Running, refine.Status);
        Assert.Equal(2, refine.AttemptCount);
        Assert.Equal(At(10), refine.StartedAt);
        Assert.Equal("simulated failure", refine.LastError);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 2 of 2 started."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a stage that is not NextStage is refused with InvalidOperationException and the job is left exactly as it
    // was: a later stage on a new job, any stage while Refine runs, and Refine once it succeeded or was skipped.
    [Theory]
    [InlineData(JobScenario.New, StageType.Generate)]
    [InlineData(JobScenario.New, StageType.Caption)]
    [InlineData(JobScenario.RefineRunning, StageType.Refine)]
    [InlineData(JobScenario.RefineRunning, StageType.Generate)]
    [InlineData(JobScenario.RefineSucceeded, StageType.Refine)]
    [InlineData(JobScenario.RefineSkipped, StageType.Refine)]
    public void StartStage_NotTheNextStage_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.StartStage(stage, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }
}
