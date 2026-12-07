using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// The stored text of each <see cref="JobStatus"/>, as the <c>status</c> column of <c>jobs</c> and the two status columns
/// of an entry about the job hold it.
/// </summary>
/// <remarks>
/// Each direction is an explicit switch with the texts written out, so renaming a member of the enum changes no stored
/// text, and a text is never parsed by a member's name. The texts are the lower-case values that the schema script
/// allows.
/// </remarks>
public static class JobStatusText
{
    /// <summary>
    /// Returns the stored text of a job status: <c>queued</c>, <c>running</c>, <c>succeeded</c>, <c>failed</c>, or
    /// <c>cancelled</c>.
    /// </summary>
    /// <param name="value">The job status.</param>
    /// <returns>The stored text.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToStored(JobStatus value)
    {
        return value switch
        {
            JobStatus.Queued => "queued",
            JobStatus.Running => "running",
            JobStatus.Succeeded => "succeeded",
            JobStatus.Failed => "failed",
            JobStatus.Cancelled => "cancelled",
            _ => throw new InvalidOperationException("The job status has no stored text."),
        };
    }

    /// <summary>
    /// Returns the job status that a stored text names. The whole text must equal one of the five texts, case included.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The job status.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="text"/> is not one of the five texts.</exception>
    public static JobStatus FromStored(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text switch
        {
            "queued" => JobStatus.Queued,
            "running" => JobStatus.Running,
            "succeeded" => JobStatus.Succeeded,
            "failed" => JobStatus.Failed,
            "cancelled" => JobStatus.Cancelled,
            _ => throw new InvalidOperationException("The stored text is not a job status."),
        };
    }
}
