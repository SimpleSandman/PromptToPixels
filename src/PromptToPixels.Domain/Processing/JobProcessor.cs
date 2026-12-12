using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Domain.Processing;

/// <summary>
/// Moves one stored job through its stages: it starts the next stage, has an <see cref="IStageRunner"/> do the work,
/// reports the outcome to the job, and repeats until no stage is next.
/// </summary>
/// <remarks>
/// <para>
/// A caller gets a <see cref="JobProcessingResult"/>. <see cref="JobProcessingResult.Finished"/> means stages ran until
/// none was next. <see cref="JobProcessingResult.NotFound"/>, <see cref="JobProcessingResult.AlreadyFinished"/>, and
/// <see cref="JobProcessingResult.NothingToStart"/> are refusals: the processor called no runner and saved nothing.
/// </para>
/// <para>
/// The job is loaded once. After that, a save follows each start and each outcome. The start save comes before any work,
/// for three reasons. A reader of the stored job sees the stage running while the work goes on. The save claims the job:
/// when another writer changed it first, the save throws <see cref="JobConcurrencyException"/> and no work is done. And
/// the raised attempt count is stored before the work, so it survives a crash during the work.
/// </para>
/// <para>
/// An exception from the runner counts as a failed attempt, with the exception's message as the error text, because a
/// runner that throws could not report its failure as an outcome. The one exception that passes through is an
/// <see cref="OperationCanceledException"/> while the caller's own token has asked for cancellation: the caller stopped
/// the work, and the stage did not fail. Every error text goes through <see cref="StageErrorText.Clean"/> before the job
/// gets it.
/// </para>
/// <para>
/// A runner that breaks its contract, by returning no outcome or an outcome of a type this class does not know, stops
/// the processor with <see cref="InvalidOperationException"/>. Counting it as a failed attempt would run the stage again,
/// and an unknown outcome could have been meant as a flag. A flag must never become a retry, because retrying a judgment
/// until it passes would defeat it.
/// </para>
/// <para>
/// The processor holds no rule of the job. Which stage is next, how many attempts a stage has, and what a failure or a
/// flag does to the job are decided by <see cref="Job"/>. An exception from the job, from the repository, or from a broken
/// contract passes through unchanged: nothing is caught, nothing is saved after it, and nothing is cleaned up.
/// </para>
/// <para>Known limits:</para>
/// <list type="bullet">
/// <item><description>A job that is stored with a stage Running stays as it is. Nothing here recovers it.</description></item>
/// <item><description>A cancellation, or an exception that passes through, leaves the stage stored as Running.</description></item>
/// <item><description>No stack trace is kept. The Domain project has no logging.</description></item>
/// <item><description>
/// For a stored job that the job's own rules cannot produce, <see cref="JobProcessingResult.Finished"/> can be returned
/// although the job is not finished.
/// </description></item>
/// </list>
/// </remarks>
public sealed class JobProcessor
{
    // Loads the job once, and saves it after each start and each outcome.
    private readonly IJobRepository _repository;

    // Does the work of each attempt.
    private readonly IStageRunner _runner;

    // Read once at each start and once at each outcome, and nowhere else.
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a processor on a repository, a runner, and a clock.</summary>
    /// <param name="repository">Loads the job and saves it after each start and each outcome.</param>
    /// <param name="runner">Does the work of each attempt.</param>
    /// <param name="timeProvider">The clock, read once at each start and once at each outcome.</param>
    /// <exception cref="ArgumentNullException">An argument is null. The exception names it.</exception>
    public JobProcessor(IJobRepository repository, IStageRunner runner, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _repository = repository;
        _runner = runner;
        _timeProvider = timeProvider;
    }

    /// <summary>Runs the stages of one stored job until no stage is next.</summary>
    /// <param name="jobId">The id of the stored job.</param>
    /// <param name="cancellationToken">Passed to every call of the repository and the runner.</param>
    /// <returns>
    /// <see cref="JobProcessingResult.NotFound"/> when no job has the id. <see cref="JobProcessingResult.AlreadyFinished"/>
    /// when no stage is next and the job is Succeeded, Failed, or Cancelled, and
    /// <see cref="JobProcessingResult.NothingToStart"/> when no stage is next and the job has another status. In these
    /// three cases no runner is called and nothing is saved. Otherwise <see cref="JobProcessingResult.Finished"/>, once
    /// the outcome of the last attempt is saved and no stage is next.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The runner returned no outcome or an outcome of an unknown type, or the job refused an outcome, as it refuses a
    /// flag for a stage other than Refine.
    /// </exception>
    /// <exception cref="JobConcurrencyException">A save lost a race with another writer.</exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> asked for cancellation, and the runner or the repository stopped because of it.
    /// </exception>
    public async Task<JobProcessingResult> ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        // The only load. Every later step works on this copy, and each save gives it the token of that save.
        Job? job = await _repository.GetAsync(jobId, cancellationToken).ConfigureAwait(false);
        if (job is null)
        {
            return JobProcessingResult.NotFound;
        }

        if (job.NextStage is null)
        {
            return IsFinished(job.Status) ? JobProcessingResult.AlreadyFinished : JobProcessingResult.NothingToStart;
        }

        // After each outcome the job decides what is next: the same stage again, the following stage, or nothing.
        while (job.NextStage is { } stage)
        {
            await RunAttemptAsync(job, stage, cancellationToken).ConfigureAwait(false);
        }

        return JobProcessingResult.Finished;
    }

    // Succeeded, Failed, and Cancelled are the job's final statuses. Job keeps that test private, so the processor makes
    // the same comparison itself.
    private static bool IsFinished(JobStatus status)
    {
        return status is JobStatus.Succeeded or JobStatus.Failed or JobStatus.Cancelled;
    }

    // The values of one attempt, read after the start, so the attempt number is the stage's raised count. The request
    // holds copies of values, never the job, so the runner cannot change the job.
    private static StageRunRequest RequestFor(Job job, StageType stage)
    {
        return new StageRunRequest
        {
            JobId = job.Id,
            Stage = stage,
            Attempt = job.Stages.Single(candidate => candidate.Type == stage).AttemptCount,
            OriginalPrompt = job.OriginalPrompt,
            Seed = job.Seed,
            WorkflowName = job.WorkflowName,
        };
    }

    // One attempt of one stage: the start and its save, the runner's work, then the outcome and its save.
    private async Task RunAttemptAsync(Job job, StageType stage, CancellationToken cancellationToken)
    {
        job.StartStage(stage, _timeProvider.GetUtcNow());
        await _repository.SaveAsync(job, cancellationToken).ConfigureAwait(false);

        // Built only after the start save, so the runner never works on an attempt whose start is not stored.
        StageRunRequest request = RequestFor(job, stage);

        StageOutcome? outcome;
        try
        {
            outcome = await _runner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
            when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The runner could not report its failure as an outcome, so its exception is the failed attempt. A
            // cancellation that the caller asked for is not a failure of the stage, and the filter lets it pass.
            job.FailStage(stage, StageErrorText.Clean(exception.Message), _timeProvider.GetUtcNow());
            await _repository.SaveAsync(job, cancellationToken).ConfigureAwait(false);
            return;
        }

        Report(job, stage, outcome);
        await _repository.SaveAsync(job, cancellationToken).ConfigureAwait(false);
    }

    // Reports a returned outcome to the job, with one read of the clock. An outcome outside the runner's contract throws
    // before the clock is read and before the job changes.
    private void Report(Job job, StageType stage, StageOutcome? outcome)
    {
        switch (outcome)
        {
            case StageSucceeded:
                job.SucceedStage(stage, _timeProvider.GetUtcNow());
                break;
            case StageFailed failed:
                job.FailStage(stage, StageErrorText.Clean(failed.Error), _timeProvider.GetUtcNow());
                break;
            case StageFlagged flagged:
                // The job refuses a flag for any stage but Refine, and that refusal passes through unchanged.
                job.FlagStage(stage, flagged.Reason, _timeProvider.GetUtcNow());
                break;
            case null:
                throw new InvalidOperationException("The stage runner returned no outcome.");
            default:
                // A fixed text that names no type, so the message is the same whatever the runner returned.
                throw new InvalidOperationException("The stage runner returned an outcome of an unknown type.");
        }
    }
}
