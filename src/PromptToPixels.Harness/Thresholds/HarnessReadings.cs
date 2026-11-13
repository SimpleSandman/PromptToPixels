namespace PromptToPixels.Harness.Thresholds;

/// <summary>
/// The readings <see cref="ThresholdEvaluator"/> checks. There is one property for each input a rule needs.
/// </summary>
/// <remarks>
/// Each property is nullable because a run can fail before it reaches a step. A null reading is
/// reported as "not measured", never treated as a pass. A later slice maps <c>MeasurementRow</c>s
/// onto this record. Keeping it separate means the rules don't depend on step names.
/// </remarks>
public sealed record HarnessReadings
{
    /// <summary>Dedicated VRAM right after ComfyUI's /free. It is also the baseline for the eject rule.</summary>
    public long? DedicatedAfterFreeBytes { get; init; }

    /// <summary>Dedicated VRAM with the LLM loaded.</summary>
    public long? DedicatedWithLlmBytes { get; init; }

    /// <summary>Shared GPU memory right after /free. It is the baseline for the shared-growth rule.</summary>
    public long? SharedAfterFreeBytes { get; init; }

    /// <summary>Shared GPU memory with the LLM loaded.</summary>
    public long? SharedWithLlmBytes { get; init; }

    /// <summary>Dedicated VRAM after the LLM was ejected.</summary>
    public long? DedicatedAfterEjectBytes { get; init; }

    /// <summary>How long the LLM took to load.</summary>
    public TimeSpan? LlmLoadTime { get; init; }

    /// <summary>How long a warm (models already loaded) image generation took.</summary>
    public TimeSpan? WarmGenerationTime { get; init; }
}