using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.MarkSaved: it sets the token and empties the pending entries and nothing else, later entries are kept as
/// usual, and no other method touches the token.
/// </summary>
/// <remarks>
/// Interview angle: the handshake between an aggregate and the code that saves it. The job hands out its pending entries
/// and learns its new token in one call, and the token is carried but never read. The tests compare whole captures, so
/// "changes nothing else" covers every value, not only the ones a test thought to check.
/// </remarks>
public class JobMarkSavedTests
{
    // Proves MarkSaved on a new job with two entries sets the token, empties the list, and leaves every other value as
    // it was.
    [Fact]
    public void MarkSaved_NewJobWithTwoEntries_SetsTokenAndEmptiesList()
    {
        Job job = Arrange(JobScenario.RefineRunning);
        Assert.Equal(2, job.PendingEvents.Count);
        JobCapture before = JobCapture.Of(job);

        job.MarkSaved(new ConcurrencyToken(7));

        Assert.Equal(new ConcurrencyToken(7), job.ConcurrencyToken);
        Assert.Empty(job.PendingEvents);
        Assert.Equal(
            before with { ConcurrencyToken = new ConcurrencyToken(7), PendingEvents = JobCapture.NoEntries },
            JobCapture.Of(job));
    }

    // Proves MarkSaved on a rebuilt job replaces the stored token with the new one and changes nothing else.
    [Fact]
    public void MarkSaved_RestoredJob_ReplacesToken()
    {
        Job job = Job.Restore(StoredJob(JobStatus.Running, AllPending()));
        Assert.Equal(new ConcurrencyToken(41), job.ConcurrencyToken);
        JobCapture before = JobCapture.Of(job);

        job.MarkSaved(new ConcurrencyToken(42));

        Assert.Equal(new ConcurrencyToken(42), job.ConcurrencyToken);
        Assert.Equal(before with { ConcurrencyToken = new ConcurrencyToken(42) }, JobCapture.Of(job));
    }

    // Proves entries recorded after MarkSaved are kept as usual: two later calls leave exactly their own entries, in the
    // order they were recorded.
    [Fact]
    public void MarkSaved_LaterCalls_KeepOnlyTheirOwnEntries()
    {
        Job job = Arrange(JobScenario.RefineRunning);
        job.MarkSaved(new ConcurrencyToken(7));

        job.SucceedStage(StageType.Refine, At(10));
        job.StartStage(StageType.Generate, At(11));

        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Succeeded, At(10), "The stage succeeded."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(11), "Attempt 1 of 2 started."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves no other method changes the token: a rebuilt job keeps it through a start, a failure, a second start, a
    // success, and a skip. Refine is already done, so these run on Generate and then skip Caption.
    [Fact]
    public void MarkSaved_OtherCalls_KeepTheToken()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Running,
            [
                StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 1, startedAt: At(1), completedAt: At(2)),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ]));
        Action[] calls =
        [
            () => job.StartStage(StageType.Generate, At(10)),
            () => job.FailStage(StageType.Generate, Error, At(11)),
            () => job.StartStage(StageType.Generate, At(12)),
            () => job.SucceedStage(StageType.Generate, At(13)),
            () => job.SkipStage(StageType.Caption, At(14)),
        ];

        foreach (Action call in calls)
        {
            call();
            Assert.Equal(new ConcurrencyToken(41), job.ConcurrencyToken);
        }

        Assert.Equal(JobStatus.Succeeded, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 1 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Pending, At(11), "Attempt 1 of 2 failed. The stage will run again."),
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(12), "Attempt 2 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Succeeded, At(13), "The stage succeeded."),
            new StageStatusChanged(StageType.Caption, StageStatus.Pending, StageStatus.Skipped, At(14), "The stage was skipped on request."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, At(14), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }
}
