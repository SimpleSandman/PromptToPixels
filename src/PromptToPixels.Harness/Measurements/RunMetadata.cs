namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// The software stack a harness run measured. Two runs are comparable only if this metadata matches,
/// so it is recorded with the results.
/// </summary>
/// <remarks>
/// <see cref="RunSummaryWriter"/> writes it into the run's JSON summary, the file that sits next to the CSV.
/// </remarks>
/// <param name="DriverVersion">GPU driver version.</param>
/// <param name="ComfyUiVersion">ComfyUI version, as reported by /system_stats.</param>
/// <param name="PyTorchVersion">PyTorch build, as reported by /system_stats (includes the ROCm/CUDA suffix).</param>
/// <param name="LlmRuntime">Name of the LLM runtime that loaded the model.</param>
/// <param name="LlmRuntimeVersion">Version of that runtime.</param>
/// <param name="ModelKey">Identifier of the LLM that was loaded.</param>
/// <param name="ContextLength">Context length the LLM was loaded with. It drives KV-cache VRAM use.</param>
public sealed record RunMetadata(
    string DriverVersion,
    string ComfyUiVersion,
    string PyTorchVersion,
    string LlmRuntime,
    string LlmRuntimeVersion,
    string ModelKey,
    int ContextLength)
{
    /// <summary>
    /// The value a text field holds when it was not collected. A fixed text, so a reader can tell "not recorded" apart
    /// from an empty value or a real version string.
    /// </summary>
    public const string NotRecorded = "not recorded";
}