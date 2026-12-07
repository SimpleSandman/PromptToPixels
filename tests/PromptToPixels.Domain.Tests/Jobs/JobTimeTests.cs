using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests that every stage method stores the time it is given at offset zero with the same instant: on the stage, on
/// the job, and on each entry it records. The times here are in whole seconds. JobTimePrecisionTests covers times finer
/// than a microsecond, which the job cuts.
/// </summary>
/// <remarks>
/// Interview angle: one time convention at the edge. Callers may pass any offset, and the job converts every time as
/// it comes in, so stored times compare and read the same everywhere. The test finds every stored time with the call's
/// instant and checks how many there are, so a time stored under a wrong instant shows up as a missing one.
/// </remarks>
public class JobTimeTests
{
    // 14:01:00 at +02:00 is 12:01:00 UTC. Every arrangement call uses At(0) to At(7), 12:00:00 to 12:00:07 UTC, so only
    // the values written by the call under test share this instant.
    private static readonly DateTimeOffset PlusTwo = new(2026, 11, 26, 14, 1, 0, TimeSpan.FromHours(2));

    // Proves each method, called with a time at +02:00, stores that instant at offset zero everywhere it stores it. The
    // expected count lists those places: a start sets the start time and two entries, and the other four calls set the
    // stage's end time, the job's end time, and two entries.
    [Theory]
    [InlineData(nameof(Job.StartStage), 3)]
    [InlineData(nameof(Job.SucceedStage), 4)]
    [InlineData(nameof(Job.FailStage), 4)]
    [InlineData(nameof(Job.FlagStage), 4)]
    [InlineData(nameof(Job.SkipStage), 4)]
    public void EveryMethod_TimeAtPlusTwo_StoresSameInstantAtOffsetZero(string method, int expectedCount)
    {
        Job job = ArrangeAndCall(method);

        DateTimeOffset[] matching = [.. StoredTimes(job).Where(static time => time.UtcTicks == PlusTwo.UtcTicks)];

        Assert.Equal(expectedCount, matching.Length);
        Assert.All(matching, static time => Assert.Equal(TimeSpan.Zero, time.Offset));
    }

    // Builds the case for one method and calls it with PlusTwo: a first start, a success of the last stage, a second
    // failure of Generate, a flag, and a skip of Caption after Generate succeeded. An unknown name throws.
    private static Job ArrangeAndCall(string method)
    {
        Job job;
        switch (method)
        {
            case nameof(Job.StartStage):
                job = NewJob();
                job.StartStage(StageType.Refine, PlusTwo);
                break;
            case nameof(Job.SucceedStage):
                job = Arrange(JobScenario.CaptionRunning);
                job.SucceedStage(StageType.Caption, PlusTwo);
                break;
            case nameof(Job.FailStage):
                job = Arrange(JobScenario.GenerateRunning);
                job.FailStage(StageType.Generate, Error, At(6));
                job.StartStage(StageType.Generate, At(7));
                job.FailStage(StageType.Generate, Error, PlusTwo);
                break;
            case nameof(Job.FlagStage):
                job = Arrange(JobScenario.RefineRunning);
                job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, PlusTwo);
                break;
            case nameof(Job.SkipStage):
                job = Arrange(JobScenario.GenerateSucceeded);
                job.SkipStage(StageType.Caption, PlusTwo);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method.");
        }

        return job;
    }

    // Every time the job holds: its own two, each stage's two, and each entry's.
    private static IEnumerable<DateTimeOffset> StoredTimes(Job job)
    {
        yield return job.CreatedAt;

        if (job.CompletedAt is { } jobCompletedAt)
        {
            yield return jobCompletedAt;
        }

        foreach (JobStage stage in job.Stages)
        {
            if (stage.StartedAt is { } startedAt)
            {
                yield return startedAt;
            }

            if (stage.CompletedAt is { } completedAt)
            {
                yield return completedAt;
            }
        }

        foreach (JobEvent entry in job.PendingEvents)
        {
            yield return entry.OccurredAt;
        }
    }
}
