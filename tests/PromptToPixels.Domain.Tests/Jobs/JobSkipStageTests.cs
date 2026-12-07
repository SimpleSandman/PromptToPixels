using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.SkipStage: skipping an optional stage without an attempt, a skip that finishes the job, a skip after a
/// failed attempt, and every skip it refuses.
/// </summary>
/// <remarks>
/// Interview angle: optional and required work in one model. Refine and Caption can be skipped and the job still
/// succeeds; Generate cannot, even when it is next. A skip leaves the attempt history alone, so a stage that never
/// started shows no start time and a stage that failed once still shows that attempt.
/// </remarks>
public class JobSkipStageTests
{
    // Proves skipping Refine on a new job ends it with no start time and no attempt, moves the job to Running, and
    // records two entries, the stage's first.
    [Fact]
    public void SkipStage_RefineOnNewJob_SkipsWithoutStartTime()
    {
        Job job = NewJob();

        job.SkipStage(StageType.Refine, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Skipped, refine.Status);
        Assert.Null(refine.StartedAt);
        Assert.Equal(At(10), refine.CompletedAt);
        Assert.Equal(0, refine.AttemptCount);
        Assert.Equal(JobStatus.Running, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Skipped, At(10), "The stage was skipped on request."),
            new JobStatusChanged(JobStatus.Queued, JobStatus.Running, At(10), "Work on the job began."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves skipping Caption after Generate succeeded ends the job as Succeeded at the skip time, with two entries, the
    // stage's first.
    [Fact]
    public void SkipStage_CaptionAfterGenerateSucceeded_SucceedsTheJob()
    {
        Job job = Arrange(JobScenario.GenerateSucceeded);
        int before = job.PendingEvents.Count;

        job.SkipStage(StageType.Caption, At(10));

        JobStage caption = job.Stages[2];
        Assert.Equal(StageStatus.Skipped, caption.Status);
        Assert.Equal(At(10), caption.CompletedAt);
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(At(10), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Caption, StageStatus.Pending, StageStatus.Skipped, At(10), "The stage was skipped on request."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, At(10), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves skipping Refine after one failed attempt keeps that attempt's count, error text, and start time, so the
    // history of the attempt survives the skip. The entry's message is true for a stage that already made an attempt.
    [Fact]
    public void SkipStage_RefineAfterOneFailure_KeepsAttemptValues()
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, Error, At(2));
        int before = job.PendingEvents.Count;

        job.SkipStage(StageType.Refine, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Skipped, refine.Status);
        Assert.Equal(1, refine.AttemptCount);
        Assert.Equal("simulated failure", refine.LastError);
        Assert.Equal(At(1), refine.StartedAt);
        Assert.Equal(At(10), refine.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Skipped, At(10), "The stage was skipped on request."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves Generate cannot be skipped even when it is the next stage: InvalidOperationException, and the job is left
    // exactly as it was.
    [Fact]
    public void SkipStage_GenerateAsNextStage_ThrowsAndChangesNothing()
    {
        Job job = Arrange(JobScenario.RefineSucceeded);
        Assert.Equal(StageType.Generate, job.NextStage);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.SkipStage(StageType.Generate, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves a stage that is not NextStage cannot be skipped: Caption on a new job, Refine while it runs or after it
    // succeeded, and Caption while Generate runs. Each is refused with InvalidOperationException and changes nothing.
    [Theory]
    [InlineData(JobScenario.New, StageType.Caption)]
    [InlineData(JobScenario.RefineRunning, StageType.Refine)]
    [InlineData(JobScenario.RefineSucceeded, StageType.Refine)]
    [InlineData(JobScenario.GenerateRunning, StageType.Caption)]
    public void SkipStage_NotTheNextStage_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.SkipStage(stage, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }
}
