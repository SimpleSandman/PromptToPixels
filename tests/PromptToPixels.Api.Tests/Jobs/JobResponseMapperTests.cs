using PromptToPixels.Api.Jobs;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests JobResponseMapper and FailureMessages on Domain jobs built in memory: the status and end time of each named
/// state, the stage order and values, the failure of each failed state, the values copied from the job, the fixed
/// sentences, and DurationMs at its limits.
/// </summary>
/// <remarks>
/// Interview angle: a mapping layer pinned without HTTP. The jobs are built through the Domain's own methods with
/// JobTestData.Arrange, or rebuilt with Restore for the two states the methods cannot reach, so every body here comes
/// from a real job state. DurationMs is tested at its edges: a missing time, an end before the start, and sub-millisecond
/// spans that must be cut, not rounded.
/// </remarks>
public class JobResponseMapperTests
{
    // Proves ToResponse writes the listed status for each named state, sets completedAt exactly for the states that
    // ended, and sets failure exactly for the failed states.
    [Theory]
    [InlineData(JobScenario.New, "queued", false, false)]
    [InlineData(JobScenario.RefineRunning, "running", false, false)]
    [InlineData(JobScenario.RefineSucceeded, "running", false, false)]
    [InlineData(JobScenario.RefineSkipped, "running", false, false)]
    [InlineData(JobScenario.GenerateRunning, "running", false, false)]
    [InlineData(JobScenario.GenerateSucceeded, "running", false, false)]
    [InlineData(JobScenario.CaptionRunning, "running", false, false)]
    [InlineData(JobScenario.Succeeded, "succeeded", true, false)]
    [InlineData(JobScenario.GenerateFailed, "failed", true, true)]
    [InlineData(JobScenario.RefineFlaggedContentRating, "failed", true, true)]
    [InlineData(JobScenario.RefineFlaggedRealPerson, "failed", true, true)]
    [InlineData(JobScenario.RefineFailedThenSkipped, "running", false, false)]
    public void ToResponse_Scenario_HasListedStatusEndAndFailure(
        JobScenario scenario,
        string status,
        bool completedAtSet,
        bool failureSet)
    {
        JobResponse response = JobResponseMapper.ToResponse(JobTestData.Arrange(scenario));

        Assert.Equal(status, response.Status);
        Assert.Equal(completedAtSet, response.CompletedAt is not null);
        Assert.Equal(failureSet, response.Failure is not null);
    }

    // Proves every named state gives exactly three stages, in the order refine, generate, caption.
    [Theory]
    [InlineData(JobScenario.New)]
    [InlineData(JobScenario.RefineRunning)]
    [InlineData(JobScenario.RefineSucceeded)]
    [InlineData(JobScenario.RefineSkipped)]
    [InlineData(JobScenario.GenerateRunning)]
    [InlineData(JobScenario.GenerateSucceeded)]
    [InlineData(JobScenario.CaptionRunning)]
    [InlineData(JobScenario.Succeeded)]
    [InlineData(JobScenario.GenerateFailed)]
    [InlineData(JobScenario.RefineFlaggedContentRating)]
    [InlineData(JobScenario.RefineFlaggedRealPerson)]
    [InlineData(JobScenario.RefineFailedThenSkipped)]
    public void ToResponse_Scenario_ListsThreeStagesInOrder(JobScenario scenario)
    {
        JobResponse response = JobResponseMapper.ToResponse(JobTestData.Arrange(scenario));

        Assert.Equal(["refine", "generate", "caption"], response.Stages.Select(static stage => stage.Type));
    }

    // Proves a new job's stages are each pending, with no attempt, no times, and no duration.
    [Fact]
    public void ToResponse_New_StagesArePendingWithNoTimes()
    {
        JobResponse response = JobResponseMapper.ToResponse(JobTestData.Arrange(JobScenario.New));

        Assert.All(response.Stages, static stage =>
        {
            Assert.Equal("pending", stage.Status);
            Assert.Equal(0, stage.AttemptCount);
            Assert.Null(stage.StartedAt);
            Assert.Null(stage.CompletedAt);
            Assert.Null(stage.DurationMs);
        });
    }

    // Proves GenerateRunning gives refine succeeded after one attempt, from At(1) to At(2), 1000 ms, and generate
    // running since At(3) with no end and no duration.
    [Fact]
    public void ToResponse_GenerateRunning_HasRefineDoneAndGenerateRunning()
    {
        JobResponse response = JobResponseMapper.ToResponse(JobTestData.Arrange(JobScenario.GenerateRunning));
        StageResponse refine = response.Stages[0];
        StageResponse generate = response.Stages[1];

        Assert.Equal("succeeded", refine.Status);
        Assert.Equal(1, refine.AttemptCount);
        Assert.Equal(JobTestData.At(1), refine.StartedAt);
        Assert.Equal(JobTestData.At(2), refine.CompletedAt);
        Assert.Equal(1000L, refine.DurationMs);
        Assert.Equal("running", generate.Status);
        Assert.Equal(JobTestData.At(3), generate.StartedAt);
        Assert.Null(generate.CompletedAt);
        Assert.Null(generate.DurationMs);
    }

    // Proves a succeeded job's stages each succeeded, with both times and a duration equal to end minus start.
    [Fact]
    public void ToResponse_Succeeded_EveryStageHasItsDuration()
    {
        JobResponse response = JobResponseMapper.ToResponse(JobTestData.Arrange(JobScenario.Succeeded));

        Assert.All(response.Stages, static stage =>
        {
            Assert.Equal("succeeded", stage.Status);
            Assert.NotNull(stage.StartedAt);
            Assert.NotNull(stage.CompletedAt);
            long expected = (stage.CompletedAt.Value - stage.StartedAt.Value).Ticks / TimeSpan.TicksPerMillisecond;
            Assert.Equal(expected, stage.DurationMs);
        });
    }

    // Proves a refine stage skipped without an attempt has no start time, an end time, and no duration.
    [Fact]
    public void ToResponse_RefineSkipped_HasEndButNoStartOrDuration()
    {
        StageResponse refine = JobResponseMapper.ToResponse(JobTestData.Arrange(JobScenario.RefineSkipped)).Stages[0];

        Assert.Equal("skipped", refine.Status);
        Assert.Null(refine.StartedAt);
        Assert.Equal(JobTestData.At(1), refine.CompletedAt);
        Assert.Null(refine.DurationMs);
    }

    // Proves a refine stage that failed once and was then skipped keeps the start of the failed attempt, so its duration
    // spans the wait before the skip: At(1) to At(5), 4000 ms, after one attempt.
    [Fact]
    public void ToResponse_RefineFailedThenSkipped_DurationSpansTheWait()
    {
        StageResponse refine = JobResponseMapper.ToResponse(JobTestData.Arrange(JobScenario.RefineFailedThenSkipped)).Stages[0];

        Assert.Equal("skipped", refine.Status);
        Assert.Equal(1, refine.AttemptCount);
        Assert.Equal(JobTestData.At(1), refine.StartedAt);
        Assert.Equal(JobTestData.At(5), refine.CompletedAt);
        Assert.Equal(4000L, refine.DurationMs);
    }

    // Proves the failure of each failed state: the stage, the kind, the reason, and the fixed sentence.
    [Theory]
    [InlineData(JobScenario.GenerateFailed, "generate", "error", null, FailureMessages.Error)]
    [InlineData(JobScenario.RefineFlaggedContentRating, "refine", "out_of_scope", "content_rating", FailureMessages.ContentRating)]
    [InlineData(JobScenario.RefineFlaggedRealPerson, "refine", "out_of_scope", "real_person", FailureMessages.RealPerson)]
    public void ToResponse_FailedScenario_HasListedFailure(
        JobScenario scenario,
        string stage,
        string kind,
        string? reason,
        string message)
    {
        FailureResponse? failure = JobResponseMapper.ToResponse(JobTestData.Arrange(scenario)).Failure;

        Assert.NotNull(failure);
        Assert.Equal(stage, failure.Stage);
        Assert.Equal(kind, failure.Kind);
        Assert.Equal(reason, failure.Reason);
        Assert.Equal(message, failure.Message);
    }

    // Proves a restored Failed job with no failed stage gets a failure with no stage, kind error, no reason, and the
    // error sentence.
    [Fact]
    public void ToResponse_RestoredFailedJobWithoutFailedStage_HasErrorWithNoStage()
    {
        Job job = Job.Restore(JobTestData.StoredJob(JobStatus.Failed, JobTestData.AllPending()));

        FailureResponse? failure = JobResponseMapper.ToResponse(job).Failure;

        Assert.NotNull(failure);
        Assert.Null(failure.Stage);
        Assert.Equal("error", failure.Kind);
        Assert.Null(failure.Reason);
        Assert.Equal(FailureMessages.Error, failure.Message);
    }

    // Proves a restored Cancelled job gives the status cancelled and no failure.
    [Fact]
    public void ToResponse_RestoredCancelledJob_IsCancelledWithoutFailure()
    {
        Job job = Job.Restore(JobTestData.StoredJob(JobStatus.Cancelled, JobTestData.AllPending()));

        JobResponse response = JobResponseMapper.ToResponse(job);

        Assert.Equal("cancelled", response.Status);
        Assert.Null(response.Failure);
    }

    // Proves the id, the prompt (the job's original prompt), the seed, the workflow name, and the creation time are the
    // job's own values.
    [Fact]
    public void ToResponse_NewJob_CopiesTheJobsValues()
    {
        Job job = JobTestData.Arrange(JobScenario.New);

        JobResponse response = JobResponseMapper.ToResponse(job);

        Assert.Equal(job.Id, response.Id);
        Assert.Equal(job.OriginalPrompt, response.Prompt);
        Assert.Equal(job.Seed, response.Seed);
        Assert.Equal(job.WorkflowName, response.WorkflowName);
        Assert.Equal(job.CreatedAt, response.CreatedAt);
    }

    // Proves a null job is refused with ArgumentNullException naming job.
    [Fact]
    public void ToResponse_Null_ThrowsArgumentNullException()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => JobResponseMapper.ToResponse(null!));

        Assert.Equal("job", exception.ParamName);
    }

    // Proves the three fixed sentences, against literals.
    [Theory]
    [InlineData(FailureMessages.ContentRating, "The request asks for content outside the safe rating.")]
    [InlineData(FailureMessages.RealPerson, "The request presents its subject as a real person.")]
    [InlineData(FailureMessages.Error, "The image could not be generated.")]
    public void FailureMessages_Constant_EqualsLiteral(string actual, string expected)
    {
        Assert.Equal(expected, actual);
    }

    // Proves the sentence of a value outside OutOfScopeReason is refused with InvalidOperationException.
    [Fact]
    public void FailureMessagesForReason_ValueOutsideEnum_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => FailureMessages.ForReason((OutOfScopeReason)999));
    }

    // Proves DurationMs: null with no start, no end, or both missing, and for an end before the start; otherwise whole
    // milliseconds, cut and not rounded: one second is 1000, 1,999 microseconds is 1, 999 microseconds is 0, and equal
    // times are 0. The times are given as microseconds after JobTestData.CreatedAt, or null for none.
    [Theory]
    [InlineData(null, null, null)]
    [InlineData(null, 0L, null)]
    [InlineData(0L, null, null)]
    [InlineData(0L, 1_000_000L, 1000L)]
    [InlineData(0L, 1_999L, 1L)]
    [InlineData(0L, 999L, 0L)]
    [InlineData(0L, 0L, 0L)]
    [InlineData(1_000L, 0L, null)]
    public void DurationMs_StartAndEnd_ReturnsListedResult(long? startMicroseconds, long? endMicroseconds, long? expected)
    {
        DateTimeOffset? start = startMicroseconds is { } s ? JobTestData.CreatedAt.AddMicroseconds(s) : null;
        DateTimeOffset? end = endMicroseconds is { } e ? JobTestData.CreatedAt.AddMicroseconds(e) : null;

        Assert.Equal(expected, JobResponseMapper.DurationMs(start, end));
    }
}
