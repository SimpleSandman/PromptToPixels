namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// The parts of ComfyUI's GET /system_stats response the harness uses: versions for the run metadata,
/// and devices for ComfyUI's view of free VRAM.
/// </summary>
/// <param name="ComfyUiVersion">The <c>system.comfyui_version</c> value.</param>
/// <param name="PyTorchVersion">The <c>system.pytorch_version</c> value, including the ROCm/CUDA build suffix.</param>
/// <param name="Devices">The reported devices. There is always at least one; the parser rejects an empty list.</param>
public sealed record SystemStats(string ComfyUiVersion, string PyTorchVersion, IReadOnlyList<GpuDevice> Devices);