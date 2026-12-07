namespace PromptToPixels.Data.Jobs;

/// <summary>
/// Thrown when the stored rows of a job cannot be read as a job: a text or a time that the mapping does not know, or
/// stage rows that are not exactly one of each stage.
/// </summary>
/// <remarks>
/// The cause is the inner exception. The message is one fixed sentence and holds no stored value, so it can be logged
/// as it is. The job's id is in <see cref="JobId"/>.
/// </remarks>
public sealed class StoredJobException : Exception
{
    /// <summary>Creates the exception for the job whose rows could not be read.</summary>
    /// <param name="jobId">The id of the job.</param>
    /// <param name="innerException">Why the rows could not be read.</param>
    public StoredJobException(Guid jobId, Exception innerException)
        : base("The stored rows of the job could not be read as a job.", innerException)
    {
        JobId = jobId;
    }

    /// <summary>The id of the job whose rows could not be read.</summary>
    public Guid JobId { get; }
}
