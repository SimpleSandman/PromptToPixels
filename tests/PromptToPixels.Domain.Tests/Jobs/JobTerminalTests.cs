using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests that a terminal job (Succeeded, Failed, or Cancelled) refuses all five stage methods and is left unchanged.
/// </summary>
/// <remarks>
/// Interview angle: isolating one cause of a refusal. Each job is rebuilt so that the call would be allowed on a running
/// job: every stage pending for a start or a skip, and Refine running for a success, a failure, or a flag. So the job
/// status is the only thing that can refuse the call, and the 15 rows cover every status with every method.
/// </remarks>
public class JobTerminalTests
{
    // Proves each stage method throws InvalidOperationException on each terminal status and leaves the job exactly as
    // it was. Every call names Refine.
    [Theory]
    [InlineData(JobStatus.Succeeded, nameof(Job.StartStage))]
    [InlineData(JobStatus.Succeeded, nameof(Job.SucceedStage))]
    [InlineData(JobStatus.Succeeded, nameof(Job.FailStage))]
    [InlineData(JobStatus.Succeeded, nameof(Job.FlagStage))]
    [InlineData(JobStatus.Succeeded, nameof(Job.SkipStage))]
    [InlineData(JobStatus.Failed, nameof(Job.StartStage))]
    [InlineData(JobStatus.Failed, nameof(Job.SucceedStage))]
    [InlineData(JobStatus.Failed, nameof(Job.FailStage))]
    [InlineData(JobStatus.Failed, nameof(Job.FlagStage))]
    [InlineData(JobStatus.Failed, nameof(Job.SkipStage))]
    [InlineData(JobStatus.Cancelled, nameof(Job.StartStage))]
    [InlineData(JobStatus.Cancelled, nameof(Job.SucceedStage))]
    [InlineData(JobStatus.Cancelled, nameof(Job.FailStage))]
    [InlineData(JobStatus.Cancelled, nameof(Job.FlagStage))]
    [InlineData(JobStatus.Cancelled, nameof(Job.SkipStage))]
    public void EveryMethod_TerminalJob_ThrowsAndChangesNothing(JobStatus status, string method)
    {
        Job job = Job.Restore(StoredJob(status, StagesFor(method)));
        JobCapture before = JobCapture.Of(job);

        Assert.Throws<InvalidOperationException>(() => Call(job, method));

        Assert.Equal(before, JobCapture.Of(job));
    }

    // The stored stages that would let the method succeed on a running job. A start or a skip needs Refine to be next, so
    // every stage is pending. A success, a failure, or a flag needs Refine running, with one attempt and a start time.
    private static StageSnapshot[] StagesFor(string method)
    {
        return method switch
        {
            nameof(Job.StartStage) or nameof(Job.SkipStage) => AllPending(),
            nameof(Job.SucceedStage) or nameof(Job.FailStage) or nameof(Job.FlagStage) =>
            [
                StoredStage(StageType.Refine, StageStatus.Running, attemptCount: 1, startedAt: At(1)),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method."),
        };
    }

    // Calls one stage method for Refine. An unknown name throws ArgumentOutOfRangeException, which fails the test's
    // InvalidOperationException check, so a typo can't pass.
    private static void Call(Job job, string method)
    {
        switch (method)
        {
            case nameof(Job.StartStage):
                job.StartStage(StageType.Refine, At(10));
                break;
            case nameof(Job.SucceedStage):
                job.SucceedStage(StageType.Refine, At(10));
                break;
            case nameof(Job.FailStage):
                job.FailStage(StageType.Refine, Error, At(10));
                break;
            case nameof(Job.FlagStage):
                job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, At(10));
                break;
            case nameof(Job.SkipStage):
                job.SkipStage(StageType.Refine, At(10));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method.");
        }
    }
}
