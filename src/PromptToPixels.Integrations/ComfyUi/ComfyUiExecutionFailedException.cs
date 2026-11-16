namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Thrown when a ComfyUI job has a history entry but did not succeed: it did not complete, or its status is not
/// "success".
/// </summary>
/// <remarks>
/// A history entry only appears once ComfyUI is done with the job, so waiting longer would not change the outcome.
/// The message holds the prompt id, the status text, and the completed flag. <see cref="Entry"/> keeps the whole
/// parsed entry.
/// </remarks>
public sealed class ComfyUiExecutionFailedException : Exception
{
    /// <summary>Creates the exception from the unsuccessful history entry.</summary>
    /// <param name="entry">The entry whose <see cref="HistoryEntry.Succeeded"/> is false.</param>
    public ComfyUiExecutionFailedException(HistoryEntry entry)
        : base(BuildMessage(entry))
    {
        Entry = entry;
    }

    /// <summary>The unsuccessful history entry.</summary>
    public HistoryEntry Entry { get; }

    // The flag is written as JSON writes it ("true"/"false"), matching the status.completed field it came from.
    private static string BuildMessage(HistoryEntry entry)
    {
        string completed = entry.Completed ? "true" : "false";
        return $"ComfyUI prompt {entry.PromptId} did not succeed: status_str \"{entry.StatusText}\", completed {completed}.";
    }
}
