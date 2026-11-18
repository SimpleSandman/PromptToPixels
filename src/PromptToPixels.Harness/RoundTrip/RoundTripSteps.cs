namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// The step names of one round-trip run, as written in the CSV's <c>step</c> column, and the order the steps run in.
/// </summary>
/// <remarks>
/// The names are lower case with underscores, so they read the same in the CSV, in logs, and in the tests.
/// <see cref="RoundTripReadingsMapper"/> matches them ordinally, case included, so a step must be written with these
/// constants, not retyped.
/// </remarks>
public static class RoundTripSteps
{
    /// <summary>The first step of a run.</summary>
    public const string Start = "start";

    /// <summary>The baseline step, second in run order. No threshold rule reads it; the rules use <see cref="AfterFree"/>.</summary>
    public const string Baseline = "baseline";

    /// <summary>The first image generation of the run (cold).</summary>
    public const string GenerateCold = "generate_cold";

    /// <summary>A warm image generation, with the models already loaded. Its elapsed time is the warm generation time.</summary>
    public const string GenerateWarm = "generate_warm";

    /// <summary>The sample right after ComfyUI's /free.</summary>
    public const string AfterFree = "after_free";

    /// <summary>The sample with the LLM loaded.</summary>
    public const string LlmLoaded = "llm_loaded";

    /// <summary>The sample after the LLM was ejected.</summary>
    public const string LlmEjected = "llm_ejected";

    /// <summary>All seven step names, in the order a run takes them.</summary>
    public static IReadOnlyList<string> InRunOrder { get; } =
    [
        Start,
        Baseline,
        GenerateCold,
        GenerateWarm,
        AfterFree,
        LlmLoaded,
        LlmEjected,
    ];
}
