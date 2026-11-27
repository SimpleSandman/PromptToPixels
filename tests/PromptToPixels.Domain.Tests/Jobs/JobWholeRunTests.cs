using PromptToPixels.Domain.Jobs;

using Xunit;

using static PromptToPixels.Domain.Tests.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests three whole runs from creation to a final status: every stage succeeding, retries and skips that still
/// succeed, and a Generate stage that fails the job. Each test checks the full list of entries.
/// </summary>
/// <remarks>
/// Interview angle: the event log as the story of a job. The other test classes check one call at a time. These read
/// the whole log in order and compare it with a list worked out by hand, so a wrong order, a missing entry, or an extra
/// one shows up across calls, not only within one.
/// </remarks>
public class JobWholeRunTests
{
    // Proves three starts and three successes end the job as Succeeded with exactly these eight entries in this order,
    // created at 2026-11-26T12:00:00Z.
    [Fact]
    public void WholeRun_EveryStageSucceeds_RecordsEightEntries()
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, Noon(0));

        job.StartStage(StageType.Refine, Noon(1));
        job.SucceedStage(StageType.Refine, Noon(3));
        job.StartStage(StageType.Generate, Noon(4));
        job.SucceedStage(StageType.Generate, Noon(20));
        job.StartStage(StageType.Caption, Noon(21));
        job.SucceedStage(StageType.Caption, Noon(25));

        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(Noon(25), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, Noon(1), "Attempt 1 of 2 started."),
            new JobStatusChanged(JobStatus.Queued, JobStatus.Running, Noon(1), "Work on the job began."),
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Succeeded, Noon(3), "The stage succeeded."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, Noon(4), "Attempt 1 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Succeeded, Noon(20), "The stage succeeded."),
            new StageStatusChanged(StageType.Caption, StageStatus.Pending, StageStatus.Running, Noon(21), "Attempt 1 of 2 started."),
            new StageStatusChanged(StageType.Caption, StageStatus.Running, StageStatus.Succeeded, Noon(25), "The stage succeeded."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, Noon(25), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves a run where Refine fails twice (and is skipped), Generate fails once and then succeeds, and Caption is
    // skipped still ends as Succeeded, with attempt counts 2, 2, and 0 and these 11 entries.
    [Fact]
    public void WholeRun_RetriesAndSkips_SucceedsWithElevenEntries()
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, Noon(0));

        job.StartStage(StageType.Refine, Noon(1));
        job.FailStage(StageType.Refine, Error, Noon(2));
        job.StartStage(StageType.Refine, Noon(3));
        job.FailStage(StageType.Refine, Error, Noon(4));
        job.StartStage(StageType.Generate, Noon(5));
        job.FailStage(StageType.Generate, Error, Noon(6));
        job.StartStage(StageType.Generate, Noon(7));
        job.SucceedStage(StageType.Generate, Noon(8));
        job.SkipStage(StageType.Caption, Noon(9));

        Assert.Equal(JobStatus.Succeeded, job.Status);
        int[] expectedCounts = [2, 2, 0];
        Assert.Equal(expectedCounts, job.Stages.Select(static stage => stage.AttemptCount).ToArray());
        Assert.Equal(11, job.PendingEvents.Count);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, Noon(1), "Attempt 1 of 2 started."),
            new JobStatusChanged(JobStatus.Queued, JobStatus.Running, Noon(1), "Work on the job began."),
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Pending, Noon(2), "Attempt 1 of 2 failed. The stage will run again."),
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, Noon(3), "Attempt 2 of 2 started."),
            new StageStatusChanged(
                StageType.Refine,
                StageStatus.Running,
                StageStatus.Skipped,
                Noon(4),
                "Attempt 2 of 2 failed. No attempts are left, and the stage is optional, so it was skipped."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, Noon(5), "Attempt 1 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Pending, Noon(6), "Attempt 1 of 2 failed. The stage will run again."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, Noon(7), "Attempt 2 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Succeeded, Noon(8), "The stage succeeded."),
            new StageStatusChanged(StageType.Caption, StageStatus.Pending, StageStatus.Skipped, Noon(9), "The stage was skipped without an attempt."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, Noon(9), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves a run where Refine succeeds and Generate fails twice ends as Failed with Caption never started, no next
    // stage, and these 8 entries.
    [Fact]
    public void WholeRun_GenerateFailsTwice_FailsWithEightEntries()
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, Noon(0));

        job.StartStage(StageType.Refine, Noon(1));
        job.SucceedStage(StageType.Refine, Noon(2));
        job.StartStage(StageType.Generate, Noon(3));
        job.FailStage(StageType.Generate, Error, Noon(4));
        job.StartStage(StageType.Generate, Noon(5));
        job.FailStage(StageType.Generate, Error, Noon(6));

        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(StageStatus.Pending, job.Stages[2].Status);
        Assert.Equal(0, job.Stages[2].AttemptCount);
        Assert.Null(job.NextStage);
        Assert.Equal(8, job.PendingEvents.Count);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Pending, StageStatus.Running, Noon(1), "Attempt 1 of 2 started."),
            new JobStatusChanged(JobStatus.Queued, JobStatus.Running, Noon(1), "Work on the job began."),
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Succeeded, Noon(2), "The stage succeeded."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, Noon(3), "Attempt 1 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Pending, Noon(4), "Attempt 1 of 2 failed. The stage will run again."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, Noon(5), "Attempt 2 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Failed, Noon(6), "Attempt 2 of 2 failed. No attempts are left."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, Noon(6), "The Generate stage failed with no attempts left."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // A time on 2026-11-26 at 12:00:00 UTC plus the given seconds, so each call's time reads as a clock time.
    private static DateTimeOffset Noon(int seconds)
    {
        return new DateTimeOffset(2026, 11, 26, 12, 0, seconds, TimeSpan.Zero);
    }
}
