using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests JobCapture, the helper behind every "changes nothing" test: two captures of one job are equal and hash alike,
/// and two captures that differ in one stage value or in the offset of one time are not equal.
/// </summary>
/// <remarks>
/// Interview angle: testing the test helper. Every "changes nothing" test compares a capture taken before a call with
/// one taken after it, so a comparison that always answered "equal" would let all of those tests pass while proving
/// nothing. These tests show that the capture tells two jobs apart, down to one value in the last item of a list and
/// the offset of a time.
/// </remarks>
public class JobCaptureTests
{
    // Proves two captures of one job, taken with no call between them, are equal and hash alike. The job has a running
    // Refine, so the capture holds three stages and two entries, and both lists take part in the comparison.
    [Fact]
    public void Equality_TwoCapturesOfOneJob_AreEqualAndHashAlike()
    {
        Job job = Arrange(JobScenario.RefineRunning);

        JobCapture first = JobCapture.Of(job);
        JobCapture second = JobCapture.Of(job);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    // Proves two jobs that differ only in the last error of the last stage give captures that are not equal, so the
    // stage list compares every item through to the last one, not only its length or its first item.
    [Fact]
    public void Equality_OneValueOfLastStageDiffers_AreNotEqual()
    {
        Job plain = Job.Restore(StoredJob(JobStatus.Queued, AllPending()));
        Job changed = Job.Restore(StoredJob(
            JobStatus.Queued,
            [
                PendingStage(StageType.Refine),
                PendingStage(StageType.Generate),
                StoredStage(StageType.Caption, StageStatus.Pending, lastError: Error),
            ]));

        Assert.NotEqual(JobCapture.Of(plain), JobCapture.Of(changed));
    }

    // Proves a capture is not equal to a copy whose creation time text shows the same instant at +02:00, so the
    // round-trip text makes the comparison cover the offset as well as the instant.
    [Fact]
    public void Equality_SameInstantAtAnotherOffset_AreNotEqual()
    {
        JobCapture capture = JobCapture.Of(NewJob());
        DateTimeOffset shifted = CreatedAt.ToOffset(TimeSpan.FromHours(2));

        Assert.Equal(CreatedAt, shifted);
        Assert.NotEqual(capture, capture with { CreatedAt = RoundTrip(shifted) });
    }
}
