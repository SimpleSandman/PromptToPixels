namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// Thrown when a save of a job lost a race: the stored job was changed or removed after this job was loaded or last
/// saved, so the save stored nothing.
/// </summary>
/// <remarks>
/// The caller loads the job again, which gives the stored state and its current token, and decides from there whether to
/// make its change once more. The message is one fixed sentence and holds no value of the job, so it can be logged as it
/// is. The job's id is in <see cref="JobId"/>.
/// </remarks>
public sealed class JobConcurrencyException : Exception
{
    /// <summary>Creates the exception for the job whose save lost the race.</summary>
    /// <param name="jobId">The id of the job.</param>
    /// <param name="innerException">
    /// What the storage reported, or null when it reported no exception, as when the stored job was gone before the save.
    /// </param>
    public JobConcurrencyException(Guid jobId, Exception? innerException)
        : base("The stored job was changed or removed after this job was loaded, so this save stored nothing.", innerException)
    {
        JobId = jobId;
    }

    /// <summary>The id of the job whose save lost the race.</summary>
    public Guid JobId { get; }
}
