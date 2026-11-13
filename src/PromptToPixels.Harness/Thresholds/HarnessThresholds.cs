using PromptToPixels.Integrations.Units;

namespace PromptToPixels.Harness.Thresholds;

/// <summary>
/// Pass/fail limits for one harness run. Every limit is inclusive: a reading equal to the limit passes.
/// </summary>
/// <remarks>
/// Memory limits are whole bytes, converted once from the binary-GB values in the spec (1 GB = 1024^3 bytes,
/// as in Task Manager, where the numbers came from). Time limits are <see cref="TimeSpan"/>, which is exact to the tick.
/// The properties are init-only, so a run can override one limit with <c>with</c> and keep the rest.
/// </remarks>
public sealed record HarnessThresholds
{
    /// <summary>The spec's default limits.</summary>
    public static HarnessThresholds Default { get; } = new();

    /// <summary>Dedicated VRAM after ComfyUI's /free must be at most 5.5 GB.</summary>
    public long MaxDedicatedAfterFreeBytes { get; init; } = ByteUnits.FromGb(5.5);

    /// <summary>Dedicated VRAM with the LLM loaded must be at most 12.5 GB.</summary>
    public long MaxDedicatedWithLlmBytes { get; init; } = ByteUnits.FromGb(12.5);

    /// <summary>Shared memory may grow by at most 0.5 GB when the LLM loads. More means it spilled out of VRAM.</summary>
    public long MaxSharedGrowthOnLlmLoadBytes { get; init; } = ByteUnits.FromGb(0.5);

    /// <summary>
    /// Dedicated VRAM after ejecting the LLM may be at most 0.5 GB above the post-/free reading.
    /// The check is one-sided: ending below the baseline passes, because only leftover memory is a problem.
    /// </summary>
    public long MaxEjectAboveFreeBytes { get; init; } = ByteUnits.FromGb(0.5);

    /// <summary>The LLM must load in at most 8 seconds.</summary>
    public TimeSpan MaxLlmLoadTime { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>A warm image generation must take at most 22 seconds.</summary>
    public TimeSpan MaxWarmGenerationTime { get; init; } = TimeSpan.FromSeconds(22);
}