using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.FlagStage: a flag fails Refine and the job at once with the reason, never retries, keeps the attempt
/// values, stops the job, and is refused for any other stage or state.
/// </summary>
/// <remarks>
/// Interview angle: a judgment is not a transient error. A failure with attempts left is retried, but a flag never is,
/// because retrying a judgment until it passes would defeat it. The tests show the difference on the first and on the
/// last attempt, and that only a running Refine can be flagged.
/// </remarks>
public class JobFlagStageTests
{
    // Proves a flag on the first attempt fails Refine with the reason, count 1, and no error text, fails the job, sets
    // both end times, and records two entries whose message is the literal name of the reason.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating, "ContentRating")]
    [InlineData(OutOfScopeReason.RealPerson, "RealPerson")]
    public void FlagStage_FirstAttempt_FailsStageAndJobWithTheReason(OutOfScopeReason reason, string expectedMessage)
    {
        Job job = Arrange(JobScenario.RefineRunning);
        int before = job.PendingEvents.Count;

        job.FlagStage(StageType.Refine, reason, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Failed, refine.Status);
        Assert.Equal(reason, refine.OutOfScopeReason);
        Assert.Equal(1, refine.AttemptCount);
        Assert.Null(refine.LastError);
        Assert.Equal(At(10), refine.CompletedAt);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(At(10), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Failed, At(10), expectedMessage),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(10), expectedMessage),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a flag on the second attempt, after an error on the first, still fails at once: count stays 2, LastError
    // keeps the earlier text because a flag does not write it, and the stage does not go back to pending.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating, "ContentRating")]
    [InlineData(OutOfScopeReason.RealPerson, "RealPerson")]
    public void FlagStage_SecondAttemptAfterError_KeepsCountAndLastError(OutOfScopeReason reason, string expectedMessage)
    {
        Job job = NewJob();
        job.StartStage(StageType.Refine, At(1));
        job.FailStage(StageType.Refine, Error, At(2));
        job.StartStage(StageType.Refine, At(3));
        int before = job.PendingEvents.Count;

        job.FlagStage(StageType.Refine, reason, At(10));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageStatus.Failed, refine.Status);
        Assert.Equal(reason, refine.OutOfScopeReason);
        Assert.Equal(2, refine.AttemptCount);
        Assert.Equal("simulated failure", refine.LastError);
        Assert.Equal(JobStatus.Failed, job.Status);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Refine, StageStatus.Running, StageStatus.Failed, At(10), expectedMessage),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(10), expectedMessage),
        ];
        Assert.Equal(expected, Added(job, before));
    }

    // Proves a flagged job goes no further: nothing is next, starting Generate is refused and changes nothing, and
    // Generate is still pending with no attempt.
    [Fact]
    public void FlagStage_AfterFlag_GenerateCannotStart()
    {
        Job job = Arrange(JobScenario.RefineRunning);
        job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, At(10));
        JobCapture before = JobCapture.Of(job);

        Assert.Null(job.NextStage);
        Assert.Throws<InvalidOperationException>(() => job.StartStage(StageType.Generate, At(11)));

        Assert.Equal(before, JobCapture.Of(job));
        JobStage generate = job.Stages[1];
        Assert.Equal(StageStatus.Pending, generate.Status);
        Assert.Equal(0, generate.AttemptCount);
    }

    // Proves only Refine can be flagged: a running Generate or Caption is refused with InvalidOperationException and the
    // job is left exactly as it was.
    [Theory]
    [InlineData(JobScenario.GenerateRunning, StageType.Generate)]
    [InlineData(JobScenario.CaptionRunning, StageType.Caption)]
    public void FlagStage_GenerateOrCaptionRunning_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.FlagStage(stage, OutOfScopeReason.ContentRating, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves Refine can be flagged only while it runs: before it started and after it succeeded the flag is refused with
    // InvalidOperationException and the job is left exactly as it was.
    [Theory]
    [InlineData(JobScenario.New, StageType.Refine)]
    [InlineData(JobScenario.RefineSucceeded, StageType.Refine)]
    public void FlagStage_RefineNotRunning_ThrowsAndChangesNothing(JobScenario scenario, StageType stage)
    {
        Job job = Arrange(scenario);
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => job.FlagStage(stage, OutOfScopeReason.ContentRating, At(10)));

        Assert.Equal(before, JobCapture.Of(job));
    }
}
