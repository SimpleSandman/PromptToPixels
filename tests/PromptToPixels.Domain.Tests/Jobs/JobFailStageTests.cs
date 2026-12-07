using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.FailStage: a failure with attempts left, the last failure of the required Generate stage and of the
/// optional stages, the error text, and every failure it refuses.
/// </summary>
/// <remarks>
/// Interview angle: a retry policy inside the aggregate. The caller only reports a failure. The job decides whether
/// the stage runs again, is skipped, or fails the whole job, from the attempt count, the limit, and whether the stage
/// is required. The error text is kept on the stage and kept out of the entries, so caller text never reaches the log.
/// </remarks>
public class JobFailStageTests
{
    // Proves a first failure of any stage sends it back to pending with count 1, the error text, its start time kept,
    // no end time and no reason, while the job stays Running and one entry is recorded.
    [Theory]
    [InlineData(StageType.Refine, JobScenario.RefineRunning, 1)]
    [InlineData(StageType.Generate, JobScenario.GenerateRunning, 3)]
    [InlineData(StageType.Caption, JobScenario.CaptionRunning, 5)]
    public void FailStage_FirstFailure_ReturnsStageToPending(StageType type, JobScenario scenario, int startedSecond)
    {
        Job job = Arrange(scenario);
        int before = job.PendingEvents.Count;

        job.FailStage(type, Error, At(10));

        JobStage stage = job.Stages.Single(candidate => candidate.Type == type);
        Assert.Equal(StageStatus.Pending, stage.Status);
        Assert.Equal(1, stage.AttemptCount);
        Assert.Equal("simulated failure", stage.LastError);
        Assert.Equal(At(startedSecond), stage.StartedAt);
        Assert.Null(stage.CompletedAt);
        Assert.Null(stage.OutOfScopeReason);
        Assert.Equal(JobStatus.Running, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(type, StageStatus.Running, StageStatus.Pending, At(10), "Attempt 1 of 2 failed. The stage will run again."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a second failure of Generate fails the stage and the job at the same time, with no reason, and records two
    // entries, the stage's first. Generate is required, so the job cannot go on.
    [Fact]
    public void FailStage_GenerateSecondFailure_FailsStageAndJob()
    {
        Job job = Arrange(JobScenario.GenerateRunning);
        job.FailStage(StageType.Generate, Error, At(6));
        job.StartStage(StageType.Generate, At(7));
        int before = job.PendingEvents.Count;

        job.FailStage(StageType.Generate, Error, At(10));

        JobStage generate = job.Stages[1];
        Assert.Equal(StageStatus.Failed, generate.Status);
        Assert.Equal(2, generate.AttemptCount);
        Assert.Equal("simulated failure", generate.LastError);
        Assert.Null(generate.OutOfScopeReason);
        Assert.Equal(At(10), generate.CompletedAt);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(At(10), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Failed, At(10), "Attempt 2 of 2 failed. No attempts are left."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(10), "The Generate stage failed with no attempts left."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a second failure of Refine skips it with its end time and no reason, while the job stays Running and
    // Generate is next. Refine is optional, so the job goes on without it.
    [Fact]
    public void FailStage_RefineSecondFailure_SkipsRefine()
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, Error, At(2));
        job.StartStage(StageType.Refine, At(3));
        int before = job.PendingEvents.Count;

        job.FailStage(StageType.Refine, Error, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Skipped, refine.Status);
        Assert.Equal(2, refine.AttemptCount);
        Assert.Equal(At(10), refine.CompletedAt);
        Assert.Null(refine.OutOfScopeReason);
        Assert.Equal(JobStatus.Running, job.Status);
        Assert.Null(job.CompletedAt);
        Assert.Equal(StageType.Generate, job.NextStage);
        JobEvent[] expected =
        [
            new StageStatusChanged(
                StageType.Refine,
                StageStatus.Running,
                StageStatus.Skipped,
                At(10),
                "Attempt 2 of 2 failed. No attempts are left, and the stage is optional, so it was skipped."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a second failure of Caption, the last stage, skips it and ends the job as Succeeded at the same time,
    // because every stage has now succeeded or been skipped.
    [Fact]
    public void FailStage_CaptionSecondFailure_SkipsCaptionAndSucceedsJob()
    {
        Job job = Arrange(JobScenario.CaptionRunning);
        job.FailStage(StageType.Caption, Error, At(6));
        job.StartStage(StageType.Caption, At(7));
        int before = job.PendingEvents.Count;

        job.FailStage(StageType.Caption, Error, At(10));

        JobStage caption = job.Stages[2];
        Assert.Equal(StageStatus.Skipped, caption.Status);
        Assert.Equal(At(10), caption.CompletedAt);
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(At(10), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(
                StageType.Caption,
                StageStatus.Running,
                StageStatus.Skipped,
                At(10),
                "Attempt 2 of 2 failed. No attempts are left, and the stage is optional, so it was skipped."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Succeeded, At(10), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a second failure replaces the error text of the first, so LastError always describes the latest failure.
    [Fact]
    public void FailStage_SecondFailure_ReplacesTheErrorText()
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, "first simulated failure", At(2));
        job.StartStage(StageType.Refine, At(3));
        int before = job.PendingEvents.Count;

        job.FailStage(StageType.Refine, "second simulated failure", At(10));

        Assert.Equal("second simulated failure", job.Stages[0].LastError);
        JobEvent[] expected =
        [
            new StageStatusChanged(
                StageType.Refine,
                StageStatus.Running,
                StageStatus.Skipped,
                At(10),
                "Attempt 2 of 2 failed. No attempts are left, and the stage is optional, so it was skipped."),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a stage that is not running is refused with InvalidOperationException and the job is left exactly as it
    // was: Refine before it started, after it succeeded, and after it was skipped.
    [Theory]
    [InlineData(JobScenario.New, StageType.Refine)]
    [InlineData(JobScenario.RefineSucceeded, StageType.Refine)]
    [InlineData(JobScenario.RefineSkipped, StageType.Refine)]
    public void FailStage_StageNotRunning_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.FailStage(stage, Error, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves a missing error text is refused on a running stage, naming error, and the job is left exactly as it was:
    // null gives ArgumentNullException, and empty or white space gives ArgumentException. A failure with no reason
    // would leave nothing to diagnose.
    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("   ", typeof(ArgumentException))]
    public void FailStage_MissingErrorText_ThrowsNamingErrorAndChangesNothing(string? error, Type expectedType)
    {
        Job job = Arrange(JobScenario.RefineRunning);
        JobCapture before = JobCapture.Of(job);

        ArgumentException exception = Assert.ThrowsAny<ArgumentException>(
            () => job.FailStage(StageType.Refine, error!, At(10)));

        Assert.IsType(expectedType, exception);
        Assert.Equal("error", exception.ParamName);
        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves the error text never reaches a pending entry: after two Generate failures whose text holds a marker word,
    // the marker is in LastError and in no message. The two calls still record exactly their own entries.
    [Fact]
    public void FailStage_TwoFailures_NoMessageHoldsTheErrorText()
    {
        const string marker = "quokka";
        const string errorWithMarker = "simulated failure " + marker;
        Job job = Arrange(JobScenario.GenerateRunning);
        int beforeFirst = job.PendingEvents.Count;

        job.FailStage(StageType.Generate, errorWithMarker, At(10));
        JobEvent[] firstAdded = Added(job, beforeFirst);
        job.StartStage(StageType.Generate, At(11));
        int beforeSecond = job.PendingEvents.Count;
        job.FailStage(StageType.Generate, errorWithMarker, At(12));

        JobEvent[] expectedFirst =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Pending, At(10), "Attempt 1 of 2 failed. The stage will run again."),
        ];
        JobEvent[] expectedSecond =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Failed, At(12), "Attempt 2 of 2 failed. No attempts are left."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(12), "The Generate stage failed with no attempts left."),
        ];
        Assert.Equal(expectedFirst, firstAdded);
        Assert.Equal(expectedSecond, Added(job, beforeSecond));
        Assert.Equal("simulated failure quokka", job.Stages[1].LastError);
        Assert.DoesNotContain(job.PendingEvents, entry => entry.Message.Contains(marker, StringComparison.Ordinal));
    }

    // Proves a rebuilt stage whose count already reached its limit, started once more, has no attempts left when it
    // fails: count 3 of 2 fails Generate and the job instead of sending it back to pending. The rule reads "below the
    // limit runs again", so every count at or above the limit ends the stage.
    [Fact]
    public void FailStage_RestoredStageStartedPastItsLimit_HasNoAttemptsLeft()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Running,
            [
                StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 1, startedAt: At(1), completedAt: At(2)),
                StoredStage(StageType.Generate, StageStatus.Pending, attemptCount: 2, lastError: Error, startedAt: At(3)),
                PendingStage(StageType.Caption),
            ]));

        job.StartStage(StageType.Generate, At(10));
        job.FailStage(StageType.Generate, Error, At(11));

        JobStage generate = job.Stages[1];
        Assert.Equal(3, generate.AttemptCount);
        Assert.Equal(StageStatus.Failed, generate.Status);
        Assert.Equal(At(11), generate.CompletedAt);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(At(11), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 3 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Failed, At(11), "Attempt 3 of 2 failed. No attempts are left."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(11), "The Generate stage failed with no attempts left."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }
}
