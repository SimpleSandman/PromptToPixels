using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Builds a job in each <see cref="StoredJobState"/>, through the job's own methods, for the repository tests.
/// </summary>
/// <remarks>
/// The seven states that <see cref="JobScenario"/> names come from <see cref="JobTestData.Arrange(JobScenario)"/>. The
/// other eight start from one of the named states and go on with the job's methods, at the times
/// <see cref="JobTestData.At(int)"/> gives and with <see cref="JobTestData.Error"/> as the error text. So every state is
/// one the rules can reach. JobRoundTripTests builds, stores, and compares every state.
/// </remarks>
public static class RepositoryStates
{
    /// <summary>Returns a new job in the given state.</summary>
    /// <param name="state">The state.</param>
    /// <returns>A job that was never stored, with the entries its moves recorded.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The state is unknown, so a typo cannot pass silently.</exception>
    public static Job Build(StoredJobState state)
    {
        Job job;
        switch (state)
        {
            case StoredJobState.New:
                return JobTestData.Arrange(JobScenario.New);
            case StoredJobState.RefineRunning:
                return JobTestData.Arrange(JobScenario.RefineRunning);
            case StoredJobState.RefineSucceeded:
                return JobTestData.Arrange(JobScenario.RefineSucceeded);
            case StoredJobState.RefineSkippedOnRequest:
                return JobTestData.Arrange(JobScenario.RefineSkipped);
            case StoredJobState.GenerateRunning:
                return JobTestData.Arrange(JobScenario.GenerateRunning);
            case StoredJobState.GenerateSucceeded:
                return JobTestData.Arrange(JobScenario.GenerateSucceeded);
            case StoredJobState.CaptionRunning:
                return JobTestData.Arrange(JobScenario.CaptionRunning);
            case StoredJobState.AllSucceeded:
                job = Build(StoredJobState.CaptionRunning);
                job.SucceedStage(StageType.Caption, JobTestData.At(6));
                return job;
            case StoredJobState.RefinePendingAfterFailure:
                job = Build(StoredJobState.RefineRunning);
                job.FailStage(StageType.Refine, JobTestData.Error, JobTestData.At(2));
                return job;
            case StoredJobState.RefineSkippedAfterFailures:
                job = Build(StoredJobState.RefinePendingAfterFailure);
                job.StartStage(StageType.Refine, JobTestData.At(3));
                job.FailStage(StageType.Refine, JobTestData.Error, JobTestData.At(4));
                return job;
            case StoredJobState.GenerateFailed:
                job = Build(StoredJobState.GenerateRunning);
                job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(4));
                job.StartStage(StageType.Generate, JobTestData.At(5));
                job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(6));
                return job;
            case StoredJobState.FlaggedContentRating:
                job = Build(StoredJobState.RefineRunning);
                job.FlagStage(StageType.Refine, OutOfScopeReason.ContentRating, JobTestData.At(2));
                return job;
            case StoredJobState.FlaggedRealPerson:
                job = Build(StoredJobState.RefineRunning);
                job.FlagStage(StageType.Refine, OutOfScopeReason.RealPerson, JobTestData.At(2));
                return job;
            case StoredJobState.CaptionSkippedOnRequest:
                job = Build(StoredJobState.GenerateSucceeded);
                job.SkipStage(StageType.Caption, JobTestData.At(5));
                return job;
            case StoredJobState.CaptionSkippedAfterFailures:
                job = Build(StoredJobState.CaptionRunning);
                job.FailStage(StageType.Caption, JobTestData.Error, JobTestData.At(6));
                job.StartStage(StageType.Caption, JobTestData.At(7));
                job.FailStage(StageType.Caption, JobTestData.Error, JobTestData.At(8));
                return job;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown state.");
        }
    }
}
