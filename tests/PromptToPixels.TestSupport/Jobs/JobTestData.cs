using System.Globalization;

using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.TestSupport.Jobs;

/// <summary>
/// Fixed values and builders shared by the job tests: one ordinary request, fixed times, jobs in named states, stored
/// snapshots for Restore, and the entries a call added.
/// </summary>
/// <remarks>
/// Every time is a fixed value, so a test that uses only these times needs no clock, and every expected time is exact.
/// Named states are built through the job's own methods, so a test starts from a state the rules can reach. Snapshots
/// are the one way to start from a state they cannot reach, such as a terminal job with a running stage.
/// </remarks>
public static class JobTestData
{
    /// <summary>An ordinary original prompt inside the content scope.</summary>
    public const string Prompt = "a lighthouse on a cliff at sunset";

    /// <summary>The seed of every job built here.</summary>
    public const long Seed = 1_234_567L;

    /// <summary>The workflow name of every job built here.</summary>
    public const string WorkflowName = "text-to-image";

    /// <summary>The error text of a failed attempt.</summary>
    public const string Error = "simulated failure";

    /// <summary>The creation time of every job built here, 2026-11-26T12:00:00Z, and the base of <see cref="At"/>.</summary>
    public static readonly DateTimeOffset CreatedAt = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The id of every rebuilt job. Restore does not check the id, so any fixed value works.</summary>
    public static readonly Guid RestoredId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

    /// <summary>The token of every rebuilt job.</summary>
    public static readonly ConcurrencyToken RestoredToken = new(41);

    /// <summary>A time the given number of seconds after <see cref="CreatedAt"/>, at offset zero.</summary>
    public static DateTimeOffset At(int seconds)
    {
        return CreatedAt.AddSeconds(seconds);
    }

    /// <summary>
    /// A time as round-trip text, which shows the instant and the offset, or null. Two times give the same text only when
    /// both match.
    /// </summary>
    public static string? RoundTrip(DateTimeOffset? time)
    {
        return time?.ToString("O", CultureInfo.InvariantCulture);
    }

    /// <summary>A new job made from the ordinary request at <see cref="CreatedAt"/>.</summary>
    public static Job NewJob()
    {
        return Job.Create(Prompt, Seed, WorkflowName, CreatedAt);
    }

    /// <summary>A new job moved into the named state through its own methods, at the times the scenario lists.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The scenario is unknown, so a typo cannot pass silently.</exception>
    public static Job Arrange(JobScenario scenario)
    {
        Job job = NewJob();
        switch (scenario)
        {
            case JobScenario.New:
                break;
            case JobScenario.RefineRunning:
                job.StartStage(StageType.Refine, At(1));
                break;
            case JobScenario.RefineSucceeded:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                break;
            case JobScenario.RefineSkipped:
                job.SkipStage(StageType.Refine, At(1));
                break;
            case JobScenario.GenerateRunning:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                job.StartStage(StageType.Generate, At(3));
                break;
            case JobScenario.GenerateSucceeded:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                job.StartStage(StageType.Generate, At(3));
                job.SucceedStage(StageType.Generate, At(4));
                break;
            case JobScenario.CaptionRunning:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                job.StartStage(StageType.Generate, At(3));
                job.SucceedStage(StageType.Generate, At(4));
                job.StartStage(StageType.Caption, At(5));
                break;
            case JobScenario.Succeeded:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                job.StartStage(StageType.Generate, At(3));
                job.SucceedStage(StageType.Generate, At(4));
                job.StartStage(StageType.Caption, At(5));
                job.SucceedStage(StageType.Caption, At(6));
                break;
            case JobScenario.GenerateFailed:
                job.StartStage(StageType.Refine, At(1));
                job.SucceedStage(StageType.Refine, At(2));
                job.StartStage(StageType.Generate, At(3));
                job.FailStage(StageType.Generate, Error, At(4));
                job.StartStage(StageType.Generate, At(5));
                job.FailStage(StageType.Generate, Error, At(6));
                break;
            case JobScenario.RefineFlaggedContentRating:
                job.StartStage(StageType.Refine, At(1));
                job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, At(2));
                break;
            case JobScenario.RefineFlaggedRealPerson:
                job.StartStage(StageType.Refine, At(1));
                job.FlagStage(StageType.Refine, OutOfScopeReason.RealPerson, At(2));
                break;
            case JobScenario.RefineFailedThenSkipped:
                job.StartStage(StageType.Refine, At(1));
                job.FailStage(StageType.Refine, Error, At(2));
                job.SkipStage(StageType.Refine, At(5));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Unknown scenario.");
        }

        return job;
    }

    /// <summary>The entries a call added: every entry after the count taken just before the call.</summary>
    public static JobEvent[] Added(Job job, int countBefore)
    {
        return [.. job.PendingEvents.Skip(countBefore)];
    }

    /// <summary>A stored stage, every value written by name. Values left out are zero or null.</summary>
    public static StageSnapshot StoredStage(
        StageType type,
        StageStatus status,
        int attemptCount = 0,
        string? lastError = null,
        OutOfScopeReason? reason = null,
        DateTimeOffset? startedAt = null,
        DateTimeOffset? completedAt = null)
    {
        return new StageSnapshot
        {
            Type = type,
            Status = status,
            AttemptCount = attemptCount,
            LastError = lastError,
            OutOfScopeReason = reason,
            StartedAt = startedAt,
            CompletedAt = completedAt,
        };
    }

    /// <summary>A stored stage that never started.</summary>
    public static StageSnapshot PendingStage(StageType type)
    {
        return StoredStage(type, StageStatus.Pending);
    }

    /// <summary>Three stored stages that never started, in sequence order.</summary>
    public static StageSnapshot[] AllPending()
    {
        return [PendingStage(StageType.Refine), PendingStage(StageType.Generate), PendingStage(StageType.Caption)];
    }

    /// <summary>
    /// A stored job with the ordinary request, <see cref="RestoredId"/>, <see cref="RestoredToken"/>, no requester, no end
    /// time, and the given status and stages.
    /// </summary>
    public static JobSnapshot StoredJob(JobStatus status, IReadOnlyList<StageSnapshot> stages)
    {
        return new JobSnapshot
        {
            Id = RestoredId,
            Status = status,
            OriginalPrompt = Prompt,
            Seed = Seed,
            WorkflowName = WorkflowName,
            RequestedBy = null,
            CreatedAt = CreatedAt,
            CompletedAt = null,
            ConcurrencyToken = RestoredToken,
            Stages = stages,
        };
    }
}
