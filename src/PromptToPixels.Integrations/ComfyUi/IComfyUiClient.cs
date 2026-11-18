namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// The public operations of <see cref="ComfyUiClient"/>, as a test seam.
/// </summary>
/// <remarks>
/// Code that drives ComfyUI depends on this interface so its own tests can use a fake instead of an HTTP client.
/// <see cref="ComfyUiClient"/> is the implementation, and its members carry the detailed docs: arguments, return values,
/// and exceptions.
/// </remarks>
public interface IComfyUiClient
{
    /// <summary>Queues an API-format workflow and returns the prompt id ComfyUI assigned.</summary>
    Task<string> SubmitPromptAsync(string workflowJson, CancellationToken ct);

    /// <summary>Reads the history entry for one prompt, or null while the job is still queued or running.</summary>
    Task<HistoryEntry?> GetHistoryAsync(string promptId, CancellationToken ct);

    /// <summary>Polls the history until the prompt has an entry, and returns it if it succeeded.</summary>
    Task<HistoryEntry> WaitForCompletionAsync(string promptId, TimeSpan pollInterval, TimeSpan timeout, CancellationToken ct);

    /// <summary>Asks ComfyUI to unload all models and free cached memory.</summary>
    Task FreeAsync(CancellationToken ct);

    /// <summary>Reads ComfyUI's versions and GPU devices.</summary>
    Task<SystemStats> GetSystemStatsAsync(CancellationToken ct);
}
