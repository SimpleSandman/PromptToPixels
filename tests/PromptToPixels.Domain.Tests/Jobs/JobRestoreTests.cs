using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.Restore: every stored value comes back, stages in sequence order, times at offset zero, no pending
/// entries, no link to the snapshot's list, the shape checks, and that a rebuilt job follows the rules from there.
/// </summary>
/// <remarks>
/// Interview angle: rebuilding an aggregate without replaying it. Restore is the one door from stored data back into
/// the model, and it checks shape only, so a stored record that is odd but well formed still loads. Each shape check has
/// its own row that breaks exactly one value of a valid snapshot, and the last two tests show a rebuilt job obeying the
/// same transitions as a new one.
/// </remarks>
public class JobRestoreTests
{
    // Proves a null snapshot is refused with ArgumentNullException naming snapshot.
    [Fact]
    public void Restore_NullSnapshot_ThrowsNamingSnapshot()
    {
        Assert.Throws<ArgumentNullException>("snapshot", () => Job.Restore(null!));
    }

    // Proves every job value comes back unchanged, including a requester, an end time, and the token.
    [Fact]
    public void Restore_EveryJobValue_ComesBack()
    {
        JobSnapshot snapshot = StoredJob(JobStatus.Succeeded, AllPending()) with
        {
            RequestedBy = "requester-1",
            CompletedAt = At(30),
            ConcurrencyToken = new ConcurrencyToken(77),
        };

        Job job = Job.Restore(snapshot);

        Assert.Equal(new Guid("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b"), job.Id);
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal("a lighthouse on a cliff at sunset", job.OriginalPrompt);
        Assert.Equal(1_234_567L, job.Seed);
        Assert.Equal("text-to-image", job.WorkflowName);
        Assert.Equal("requester-1", job.RequestedBy);
        Assert.Equal(CreatedAt, job.CreatedAt);
        Assert.Equal(At(30), job.CompletedAt);
        Assert.Equal(new ConcurrencyToken(77), job.ConcurrencyToken);
    }

    // Proves every value of a stage comes back for a failed stage that has all seven stored values set, and that its
    // sequence comes from its type.
    [Fact]
    public void Restore_FailedStageWithEveryValue_ComesBack()
    {
        StageSnapshot failedRefine = StoredStage(
            StageType.Refine,
            StageStatus.Failed,
            attemptCount: 2,
            lastError: Error,
            reason: OutOfScopeReason.ContentRating,
            startedAt: At(3),
            completedAt: At(4));

        Job job = Job.Restore(StoredJob(
            JobStatus.Failed,
            [failedRefine, PendingStage(StageType.Generate), PendingStage(StageType.Caption)]));

        JobStage refine = job.Stages[0];
        Assert.Equal(StageType.Refine, refine.Type);
        Assert.Equal(1, refine.Sequence);
        Assert.Equal(StageStatus.Failed, refine.Status);
        Assert.Equal(2, refine.AttemptCount);
        Assert.Equal("simulated failure", refine.LastError);
        Assert.Equal(OutOfScopeReason.ContentRating, refine.OutOfScopeReason);
        Assert.Equal(At(3), refine.StartedAt);
        Assert.Equal(At(4), refine.CompletedAt);
    }

    // Proves stages listed as Caption, Refine, Generate come back in sequence order with sequences 1, 2, 3, and that each
    // keeps its own values: every stage has a different attempt count, so a stage placed by position would show it.
    [Fact]
    public void Restore_StagesOutOfOrder_ComeBackInSequenceOrder()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Running,
            [
                PendingStage(StageType.Caption),
                StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 2, startedAt: At(1), completedAt: At(2)),
                StoredStage(StageType.Generate, StageStatus.Running, attemptCount: 1, startedAt: At(3)),
            ]));

        StageType[] expectedTypes = [StageType.Refine, StageType.Generate, StageType.Caption];
        int[] expectedSequences = [1, 2, 3];
        int[] expectedCounts = [2, 1, 0];
        Assert.Equal(expectedTypes, job.Stages.Select(static stage => stage.Type).ToArray());
        Assert.Equal(expectedSequences, job.Stages.Select(static stage => stage.Sequence).ToArray());
        Assert.Equal(expectedCounts, job.Stages.Select(static stage => stage.AttemptCount).ToArray());
    }

    // Proves stored times given at +02:00 come back at offset zero with the same instants: the creation time, the job's
    // end time, and a stage's start and end times.
    [Fact]
    public void Restore_TimesAtPlusTwo_StoredAtOffsetZero()
    {
        TimeSpan plusTwo = TimeSpan.FromHours(2);
        JobSnapshot snapshot = StoredJob(
            JobStatus.Running,
            [
                StoredStage(
                    StageType.Refine,
                    StageStatus.Succeeded,
                    attemptCount: 1,
                    startedAt: new DateTimeOffset(2026, 11, 26, 14, 0, 5, plusTwo),
                    completedAt: new DateTimeOffset(2026, 11, 26, 14, 0, 10, plusTwo)),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ]) with
        {
            CreatedAt = new DateTimeOffset(2026, 11, 26, 14, 0, 0, plusTwo),
            CompletedAt = new DateTimeOffset(2026, 11, 26, 14, 0, 30, plusTwo),
        };

        Job job = Job.Restore(snapshot);

        Assert.Equal("2026-11-26T12:00:00.0000000+00:00", RoundTrip(job.CreatedAt));
        Assert.Equal("2026-11-26T12:00:30.0000000+00:00", RoundTrip(job.CompletedAt));
        Assert.Equal("2026-11-26T12:00:05.0000000+00:00", RoundTrip(job.Stages[0].StartedAt));
        Assert.Equal("2026-11-26T12:00:10.0000000+00:00", RoundTrip(job.Stages[0].CompletedAt));
    }

    // Proves a rebuilt job has no pending entries: loading a job is not a status change.
    [Fact]
    public void Restore_HasNoPendingEvents()
    {
        Job job = Job.Restore(StoredJob(JobStatus.Running, AllPending()));

        Assert.Empty(job.PendingEvents);
    }

    // Proves the job keeps no link to the list it was given: clearing that list afterwards leaves the job's three stages
    // and every other value as they were.
    [Fact]
    public void Restore_ListClearedAfterwards_JobStagesUnchanged()
    {
        List<StageSnapshot> stages = [.. AllPending()];
        Job job = Job.Restore(StoredJob(JobStatus.Queued, stages));
        JobCapture before = JobCapture.Of(job);

        stages.Clear();

        Assert.Equal(3, job.Stages.Count);
        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves Restore does not compare the job status with the stage statuses: a succeeded job with a pending stage loads
    // as stored.
    [Fact]
    public void Restore_SucceededJobWithPendingStage_IsAccepted()
    {
        Job job = Job.Restore(StoredJob(JobStatus.Succeeded, AllPending()));

        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(StageStatus.Pending, job.Stages[0].Status);
    }

    // Proves each shape violation is refused with exactly ArgumentException whose ParamName is snapshot. Each row breaks
    // one value of a valid snapshot.
    [Theory]
    [InlineData("NullOriginalPrompt")]
    [InlineData("NullWorkflowName")]
    [InlineData("SeedMinusOne")]
    [InlineData("NullToken")]
    [InlineData("NullStageList")]
    [InlineData("NullStageEntry")]
    [InlineData("TwoStages")]
    [InlineData("TwoRefineOneGenerate")]
    [InlineData("FourStages")]
    [InlineData("AttemptCountMinusOne")]
    [InlineData("ReasonOnPending")]
    [InlineData("ReasonOnRunning")]
    [InlineData("ReasonOnSucceeded")]
    [InlineData("ReasonOnSkipped")]
    public void Restore_ShapeViolation_ThrowsNamingSnapshot(string violation)
    {
        JobSnapshot snapshot = Broken(violation);

        Assert.Throws<ArgumentException>("snapshot", () => Job.Restore(snapshot));
    }

    // Proves an out-of-scope reason on a failed stage is accepted and readable on the rebuilt stage, since a flag always
    // leaves its stage failed.
    [Fact]
    public void Restore_ReasonOnFailedStage_IsAccepted()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Failed,
            [
                StoredStage(
                    StageType.Refine,
                    StageStatus.Failed,
                    attemptCount: 1,
                    reason: OutOfScopeReason.RealPerson,
                    startedAt: At(1),
                    completedAt: At(2)),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ]));

        Assert.Equal(OutOfScopeReason.RealPerson, job.Stages[0].OutOfScopeReason);
    }

    // Proves a rebuilt running job with Refine succeeded goes on from there: Generate is next, and starting it gives
    // count 1 and one entry, with no job entry because the job is already running.
    [Fact]
    public void Restore_RunningJobWithRefineSucceeded_StartsGenerate()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Running,
            [
                StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 1, startedAt: At(1), completedAt: At(2)),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ]));

        Assert.Equal(StageType.Generate, job.NextStage);
        job.StartStage(StageType.Generate, At(10));

        Assert.Equal(StageStatus.Running, job.Stages[1].Status);
        Assert.Equal(1, job.Stages[1].AttemptCount);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 1 of 2 started."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // Proves a rebuilt Generate with one failed attempt already counted uses its last attempt next: a start gives count
    // 2, and the next failure fails Generate and the job.
    [Fact]
    public void Restore_GeneratePendingAfterOneFailure_NextFailureFailsJob()
    {
        Job job = Job.Restore(StoredJob(
            JobStatus.Running,
            [
                StoredStage(StageType.Refine, StageStatus.Succeeded, attemptCount: 1, startedAt: At(1), completedAt: At(2)),
                StoredStage(StageType.Generate, StageStatus.Pending, attemptCount: 1, lastError: Error, startedAt: At(3)),
                PendingStage(StageType.Caption),
            ]));

        job.StartStage(StageType.Generate, At(10));
        job.FailStage(StageType.Generate, Error, At(11));

        Assert.Equal(2, job.Stages[1].AttemptCount);
        Assert.Equal(StageStatus.Failed, job.Stages[1].Status);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(At(11), job.CompletedAt);
        JobEvent[] expected =
        [
            new StageStatusChanged(StageType.Generate, StageStatus.Pending, StageStatus.Running, At(10), "Attempt 2 of 2 started."),
            new StageStatusChanged(StageType.Generate, StageStatus.Running, StageStatus.Failed, At(11), "Attempt 2 of 2 failed. No attempts are left."),
            new JobStatusChanged(JobStatus.Running, JobStatus.Failed, At(11), "The Generate stage failed with no attempts left."),
        ];
        Assert.Equal(expected, Added(job, 0));
    }

    // A valid snapshot (running, three pending stages) with exactly one shape violation. An unknown name throws, so a
    // typo in a row can't pass without testing anything.
    private static JobSnapshot Broken(string violation)
    {
        JobSnapshot valid = StoredJob(JobStatus.Running, AllPending());
        return violation switch
        {
            "NullOriginalPrompt" => valid with { OriginalPrompt = null! },
            "NullWorkflowName" => valid with { WorkflowName = null! },
            "SeedMinusOne" => valid with { Seed = -1 },
            "NullToken" => valid with { ConcurrencyToken = null },
            "NullStageList" => valid with { Stages = null! },
            "NullStageEntry" => valid with
            {
                Stages = [PendingStage(StageType.Refine), null!, PendingStage(StageType.Caption)],
            },
            "TwoStages" => valid with { Stages = [PendingStage(StageType.Refine), PendingStage(StageType.Generate)] },
            "TwoRefineOneGenerate" => valid with
            {
                Stages = [PendingStage(StageType.Refine), PendingStage(StageType.Refine), PendingStage(StageType.Generate)],
            },
            "FourStages" => valid with
            {
                Stages =
                [
                    PendingStage(StageType.Refine),
                    PendingStage(StageType.Generate),
                    PendingStage(StageType.Caption),
                    PendingStage(StageType.Caption),
                ],
            },
            "AttemptCountMinusOne" => valid with
            {
                Stages =
                [
                    StoredStage(StageType.Refine, StageStatus.Pending, attemptCount: -1),
                    PendingStage(StageType.Generate),
                    PendingStage(StageType.Caption),
                ],
            },
            "ReasonOnPending" => WithReasonOnRefine(valid, StageStatus.Pending),
            "ReasonOnRunning" => WithReasonOnRefine(valid, StageStatus.Running),
            "ReasonOnSucceeded" => WithReasonOnRefine(valid, StageStatus.Succeeded),
            "ReasonOnSkipped" => WithReasonOnRefine(valid, StageStatus.Skipped),
            _ => throw new ArgumentOutOfRangeException(nameof(violation), violation, "Unknown violation."),
        };
    }

    // The valid snapshot with a Refine stage of the given status that carries an out-of-scope reason.
    private static JobSnapshot WithReasonOnRefine(JobSnapshot valid, StageStatus status)
    {
        return valid with
        {
            Stages =
            [
                StoredStage(StageType.Refine, status, reason: OutOfScopeReason.ContentRating),
                PendingStage(StageType.Generate),
                PendingStage(StageType.Caption),
            ],
        };
    }
}
