namespace PromptToPixels.Harness.Thresholds;

/// <summary>
/// The readings <see cref="ThresholdEvaluator"/> checks. There is one property for each input a rule needs.
/// </summary>
/// <remarks>
/// Each property is nullable because a run can fail before it reaches a step. A null reading is
/// reported as "not measured", never treated as a pass. <see cref="RoundTrip.RoundTripReadingsMapper"/> maps
/// <c>MeasurementRow</c>s onto this record. Keeping it separate means the rules don't depend on step names.
/// A reading that is present is never negative. Setting one below zero, in an object initializer or a
/// <c>with</c> expression, throws <see cref="ArgumentOutOfRangeException"/> naming the property. A negative
/// reading is a measuring bug, not a failed rule, so it is rejected here, and the evaluator only compares
/// valid readings with limits. The differences the evaluator computes can still be negative, and that is fine.
/// </remarks>
public sealed record HarnessReadings
{
    /// <summary>Dedicated VRAM right after ComfyUI's /free. It is also the baseline for the eject rule.</summary>
    public long? DedicatedAfterFreeBytes { get; init => field = NonNegative.Require(value, nameof(DedicatedAfterFreeBytes)); }

    /// <summary>Dedicated VRAM with the LLM loaded.</summary>
    public long? DedicatedWithLlmBytes { get; init => field = NonNegative.Require(value, nameof(DedicatedWithLlmBytes)); }

    /// <summary>Shared GPU memory right after /free. It is the baseline for the shared-growth rule.</summary>
    public long? SharedAfterFreeBytes { get; init => field = NonNegative.Require(value, nameof(SharedAfterFreeBytes)); }

    /// <summary>Shared GPU memory with the LLM loaded.</summary>
    public long? SharedWithLlmBytes { get; init => field = NonNegative.Require(value, nameof(SharedWithLlmBytes)); }

    /// <summary>Dedicated VRAM after the LLM was ejected.</summary>
    public long? DedicatedAfterEjectBytes { get; init => field = NonNegative.Require(value, nameof(DedicatedAfterEjectBytes)); }

    /// <summary>How long the LLM took to load.</summary>
    public TimeSpan? LlmLoadTime { get; init => field = NonNegative.Require(value, nameof(LlmLoadTime)); }

    /// <summary>How long a warm (models already loaded) image generation took.</summary>
    public TimeSpan? WarmGenerationTime { get; init => field = NonNegative.Require(value, nameof(WarmGenerationTime)); }
}