using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.SucceedStage: a stage that succeeds, the job that succeeds with its last stage, and every success it
/// refuses.
/// </summary>
/// <remarks>
/// Interview angle: completion as a rule, not a flag a caller sets. No method says "the job succeeded". The job decides
/// that itself when every stage has succeeded or been skipped, and it records its own entry right after the stage's.
/// The refused cases show that only a running stage can succeed.
/// </remarks>
public class JobSucceedStageTests
{
    // Proves Refine succeeds with its end time while the job stays Running with no end time, and one entry is recorded.
    [Fact]
    public void SucceedStage_Refine_JobStaysRunning()
    {
        Job job = Arrange(JobScenario.RefineRunning);
        int before = job.PendingEvents.Count;

        job.SucceedStage(StageType.Refine, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Succeeded, refine.Status);
        Assert.Equal(At(10), refine.CompletedAt);
        Assert.Equal(JobStatus.Running, job.Status);
        Assert.Null(job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Succeeded, At(10), "The stage succeeded."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves the last stage's success ends the job as Succeeded at the same time, with two entries, the stage's first.
    [Fact]
    public void SucceedStage_CaptionLast_SucceedsTheJob()
    {
        Job job = Arrange(JobScenario.CaptionRunning);
        int before = job.PendingEvents.Count;

        job.SucceedStage(StageType.Caption, At(10));

        JobStage caption = job.Stages[2];
        Assert.Equal(StageStatus.Succeeded, caption.Status);
        Assert.Equal(At(10), caption.CompletedAt);
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(At(10), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Caption, StageStatus.Running, StageStatus.Succeeded, At(10), "The stage succeeded."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, At(10), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a stage that is not running is refused with InvalidOperationException and the job is left exactly as it
    // was: Refine before it started, after it succeeded, after it was skipped, and Generate while Refine runs.
    [Theory]
    [InlineData(JobScenario.New, StageType.Refine)]
    [InlineData(JobScenario.RefineSucceeded, StageType.Refine)]
    [InlineData(JobScenario.RefineRunning, StageType.Generate)]
    [InlineData(JobScenario.RefineSkipped, StageType.Refine)]
    public void SucceedStage_StageNotRunning_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.SucceedStage(stage, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }
}
