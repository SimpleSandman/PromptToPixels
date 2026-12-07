using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// The stored text of each <see cref="StageStatus"/>, as the <c>status</c> column of <c>job_stages</c> and the two status
/// columns of an entry about a stage hold it.
/// </summary>
/// <remarks>
/// Each direction is an explicit switch with the texts written out, so renaming a member of the enum changes no stored
/// text, and a text is never parsed by a member's name. The texts are the lower-case values that the schema script
/// allows.
/// </remarks>
public static class StageStatusText
{
    /// <summary>
    /// Returns the stored text of a stage status: <c>pending</c>, <c>running</c>, <c>succeeded</c>, <c>failed</c>, or
    /// <c>skipped</c>.
    /// </summary>
    /// <param name="value">The stage status.</param>
    /// <returns>The stored text.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToStored(StageStatus value)
    {
        return value switch
        {
            StageStatus.Pending => "pending",
            StageStatus.Running => "running",
            StageStatus.Succeeded => "succeeded",
            StageStatus.Failed => "failed",
            StageStatus.Skipped => "skipped",
            _ => throw new InvalidOperationException("The stage status has no stored text."),
        };
    }

    /// <summary>
    /// Returns the stage status that a stored text names. The whole text must equal one of the five texts, case
    /// included.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The stage status.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="text"/> is not one of the five texts.</exception>
    public static StageStatus FromStored(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text switch
        {
            "pending" => StageStatus.Pending,
            "running" => StageStatus.Running,
            "succeeded" => StageStatus.Succeeded,
            "failed" => StageStatus.Failed,
            "skipped" => StageStatus.Skipped,
            _ => throw new InvalidOperationException("The stored text is not a stage status."),
        };
    }
}
