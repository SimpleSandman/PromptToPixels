namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// The parts of one ComfyUI GET /history/{prompt_id} entry the client uses: whether the job finished, how it ended,
/// and the images it saved.
/// </summary>
/// <param name="PromptId">The prompt id the entry belongs to.</param>
/// <param name="Completed">The <c>status.completed</c> value.</param>
/// <param name="StatusText">The <c>status.status_str</c> value, such as "success".</param>
/// <param name="Images">Every image in <c>outputs</c>, in the order of the response. Empty when nothing was saved.</param>
public sealed record HistoryEntry(string PromptId, bool Completed, string StatusText, IReadOnlyList<OutputImage> Images)
{
    /// <summary>
    /// True only when the job completed and ComfyUI reported "success". The comparison is ordinal, so "Success" or
    /// " success" does not count: an unexpected status is treated as a failure rather than guessed at.
    /// </summary>
    public bool Succeeded => Completed && string.Equals(StatusText, "success", StringComparison.Ordinal);
}
