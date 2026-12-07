namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// One status change that a job recorded. It waits in <see cref="Job.PendingEvents"/> until the job is marked as saved.
/// </summary>
/// <remarks>
/// The job records every status change itself, so no change can happen without its entry. The message is a fixed text
/// chosen by the kind of change. It never holds the error text that a caller passed to
/// <see cref="Job.FailStage(StageType, string, DateTimeOffset)"/>, which goes to <see cref="JobStage.LastError"/> only.
/// </remarks>
/// <param name="OccurredAt">
/// When the change happened: the time passed to the call that made it, kept at offset zero and in whole microseconds.
/// </param>
/// <param name="Message">A fixed text that says what happened.</param>
public abstract record JobEvent(DateTimeOffset OccurredAt, string Message);
