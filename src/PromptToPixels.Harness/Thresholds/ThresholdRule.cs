namespace PromptToPixels.Harness.Thresholds;

/// <summary>
/// One value per harness rule, so callers and tests can tell which rule failed without parsing message text.
/// </summary>
public enum ThresholdRule
{
    /// <summary>Dedicated VRAM after /free is at most the limit.</summary>
    DedicatedAfterFree,

    /// <summary>Dedicated VRAM with the LLM loaded is at most the limit.</summary>
    DedicatedWithLlm,

    /// <summary>Shared memory growth when the LLM loads is at most the limit.</summary>
    SharedGrowthOnLlmLoad,

    /// <summary>Dedicated VRAM after eject is no more than the limit above the post-/free reading.</summary>
    EjectAboveFree,

    /// <summary>LLM load time is at most the limit.</summary>
    LlmLoadTime,

    /// <summary>Warm generation time is at most the limit.</summary>
    WarmGenerationTime,
}