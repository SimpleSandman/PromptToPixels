using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests that the job keeps every time in whole microseconds: a time with digits below a microsecond is cut, never
/// rounded, wherever it enters the job, and a time in whole microseconds is kept as it is.
/// </summary>
/// <remarks>
/// Interview angle: making the domain agree with its store. A stored job keeps its times in whole microseconds, while a
/// .NET time counts in ticks of 100 nanoseconds, so a job that kept a finer time would not equal its own stored form.
/// The job cuts each time where it comes in, so a job and its reloaded copy compare exactly. Every expected time is the
/// base plus a tick count written as a literal, never computed by the code under test, and every comparison uses
/// round-trip text, so it covers the offset as well as the instant.
/// </remarks>
public class JobTimePrecisionTests
{
    // The time of the call under test: 10.1234561 seconds after CreatedAt, so its seventh decimal digit is 1. Every
    // arrangement uses At(1) to At(7), so only the values the call under test writes can hold this time.
    private static readonly DateTimeOffset CallTime = CreatedAt.AddTicks(101_234_561);

    // Proves Create cuts the digit below a microsecond and never rounds it: ticks that end in 1, 5, or 9 all give the
    // creation time 1,234,560 ticks after the base, at offset zero.
    [Theory]
    [InlineData(1_234_561L)]
    [InlineData(1_234_565L)]
    [InlineData(1_234_569L)]
    public void Create_TicksBelowMicrosecond_AreCutNotRounded(long givenTicks)
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, CreatedAt.AddTicks(givenTicks));

        Assert.Equal(RoundTrip(CreatedAt.AddTicks(1_234_560)), RoundTrip(job.CreatedAt));
    }

    // Proves Create keeps a time that is already in whole microseconds exactly as it was given.
    [Fact]
    public void Create_WholeMicroseconds_KeepsTime()
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, CreatedAt.AddTicks(1_234_560));

        Assert.Equal(RoundTrip(CreatedAt.AddTicks(1_234_560)), RoundTrip(job.CreatedAt));
    }

    // Proves the cut applies to the instant whatever the offset: 14:00:00 at +02:00 plus 1,234,567 ticks is stored as
    // 12:00:00 UTC plus 1,234,560 ticks, at offset zero.
    [Fact]
    public void Create_PlusTwoWithSeventhDigit_StoresCutInstantAtOffsetZero()
    {
        DateTimeOffset plusTwo = new DateTimeOffset(2026, 11, 26, 14, 0, 0, TimeSpan.FromHours(2)).AddTicks(1_234_567);

        Job job = Job.Create(Prompt, Seed, WorkflowName, plusTwo);

        Assert.Equal(RoundTrip(CreatedAt.AddTicks(1_234_560)), RoundTrip(job.CreatedAt));
    }

    // Proves each stage method cuts the time it is given everywhere it stores it. The expected count lists those
    // places: a start sets the start time and two entries, and the other four calls each end the job, so they set the
    // stage's end time, the job's end time, and two entries.
    [Theory]
    [InlineData(nameof(Job.StartStage), 3)]
    [InlineData(nameof(Job.SucceedStage), 4)]
    [InlineData(nameof(Job.FailStage), 4)]
    [InlineData(nameof(Job.FlagStage), 4)]
    [InlineData(nameof(Job.SkipStage), 4)]
    public void EveryMethod_TimeWithSeventhDigit_StoresCutTime(string method, int expectedCount)
    {
        (Job job, StageType stage, int countBefore) = ArrangeAndCall(method);

        string?[] written = [.. TimesWrittenByCall(method, job, stage, countBefore)];

        Assert.Equal(expectedCount, written.Length);
        Assert.All(written, static time => Assert.Equal(RoundTrip(CreatedAt.AddTicks(101_234_560)), time));
    }

    // Proves Restore cuts all four times a snapshot can hold: the job's creation and end times and a stage's start and
    // end times, each given with a seventh digit. Restore checks shape only, so the statuses need not fit together.
    [Fact]
    public void Restore_FourTimesWithSeventhDigit_CutsEach()
    {
        JobSnapshot snapshot = StoredJob(
            JobStatus.Succeeded,
            [
                StoredStage(
                    StageType.Refine,
                    StageStatus.Succeeded,
                    attemptCount: 1,
                    startedAt: CreatedAt.AddTicks(11_234_563),
                    completedAt: CreatedAt.AddTicks(21_234_565)),
                StoredStage(StageType.Generate, StageStatus.Skipped),
                StoredStage(StageType.Caption, StageStatus.Skipped),
            ]) with
        {
            CreatedAt = CreatedAt.AddTicks(1_234_561),
            CompletedAt = CreatedAt.AddTicks(31_234_569),
        };

        Job job = Job.Restore(snapshot);
        JobStage refine = job.Stages[0];

        Assert.Equal(RoundTrip(CreatedAt.AddTicks(1_234_560)), RoundTrip(job.CreatedAt));
        Assert.Equal(RoundTrip(CreatedAt.AddTicks(31_234_560)), RoundTrip(job.CompletedAt));
        Assert.Equal(RoundTrip(CreatedAt.AddTicks(11_234_560)), RoundTrip(refine.StartedAt));
        Assert.Equal(RoundTrip(CreatedAt.AddTicks(21_234_560)), RoundTrip(refine.CompletedAt));
    }

    // Builds the case for one method and calls it at CallTime: a first start of Refine, a success of Caption, a second
    // failure of Generate, a flag of Refine, and a skip of Caption after Generate succeeded. Returns the job, the stage
    // the call changed, and the number of entries before the call. An unknown name throws.
    private static (Job Job, StageType Stage, int CountBefore) ArrangeAndCall(string method)
    {
        Job job;
        StageType stage;
        int countBefore;
        switch (method)
        {
            case nameof(Job.StartStage):
                job = NewJob();
                stage = StageType.Refine;
                countBefore = job.PendingEvents.Count;
                job.StartStage(stage, CallTime);
                break;
            case nameof(Job.SucceedStage):
                job = Arrange(JobScenario.CaptionRunning);
                stage = StageType.Caption;
                countBefore = job.PendingEvents.Count;
                job.SucceedStage(stage, CallTime);
                break;
            case nameof(Job.FailStage):
                job = Arrange(JobScenario.GenerateRunning);
                stage = StageType.Generate;
                job.FailStage(stage, Error, At(4));
                job.StartStage(stage, At(5));
                countBefore = job.PendingEvents.Count;
                job.FailStage(stage, Error, CallTime);
                break;
            case nameof(Job.FlagStage):
                job = Arrange(JobScenario.RefineRunning);
                stage = StageType.Refine;
                countBefore = job.PendingEvents.Count;
                job.FlagStage(stage, OutOfScopeReason.ContentRating, CallTime);
                break;
            case nameof(Job.SkipStage):
                job = Arrange(JobScenario.GenerateSucceeded);
                stage = StageType.Caption;
                countBefore = job.PendingEvents.Count;
                job.SkipStage(stage, CallTime);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method.");
        }

        return (job, stage, countBefore);
    }

    // Every time the call wrote, as round-trip text: the stage's start time for a start, or the stage's and the job's end
    // times for the other four, then the time of each entry the call added.
    private static IEnumerable<string?> TimesWrittenByCall(string method, Job job, StageType stage, int countBefore)
    {
        JobStage target = job.Stages.Single(candidate => candidate.Type == stage);
        if (string.Equals(method, nameof(Job.StartStage), StringComparison.Ordinal))
        {
            yield return RoundTrip(target.StartedAt);
        }
        else
        {
            yield return RoundTrip(target.CompletedAt);
            yield return RoundTrip(job.CompletedAt);
        }

        foreach (JobEvent entry in Added(job, countBefore))
        {
            yield return RoundTrip(entry.OccurredAt);
        }
    }
}
