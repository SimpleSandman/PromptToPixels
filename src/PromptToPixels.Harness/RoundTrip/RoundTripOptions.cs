using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// The settings of one <see cref="RoundTripRunner"/> run: the workflow graph, the software stack to record, the limits,
/// and three time values.
/// </summary>
/// <remarks>
/// This record holds values only. <see cref="RoundTripRunner.RunAsync"/> checks every rule below before it calls
/// anything, so a bad value fails before a model is loaded or unloaded. The three time defaults are choices, not
/// measurements: the 250 ms poll interval was picked, and the 2 s settle wait and the 120 s generation timeout are
/// guesses to tune after real runs.
/// </remarks>
public sealed record RoundTripOptions
{
    /// <summary>
    /// The text-to-image workflow graph in API format. The runner submits it twice, each time with its own seed set
    /// by <see cref="Integrations.ComfyUi.WorkflowSeed"/>. Must not be null.
    /// </summary>
    public required string WorkflowJson { get; init; }

    /// <summary>
    /// The software stack to record with the run. The runner replaces <see cref="RunMetadata.ComfyUiVersion"/> and
    /// <see cref="RunMetadata.PyTorchVersion"/> with the values ComfyUI reports and keeps the other fields. Must not be
    /// null.
    /// </summary>
    public required RunMetadata Stack { get; init; }

    /// <summary>
    /// The limits. The runner itself uses only <see cref="HarnessThresholds.MaxDedicatedAfterFreeBytes"/>, to decide
    /// whether to load the LLM. Must not be null.
    /// </summary>
    public HarnessThresholds Thresholds { get; init; } = HarnessThresholds.Default;

    /// <summary>
    /// How long the wait for a generation pauses between two history polls. Must be greater than zero. The default of
    /// 250 ms is a chosen value, not a measured one.
    /// </summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long the wait for one generation may last. Must be greater than zero. The default of 120 s is a guess to
    /// tune after real runs.
    /// </summary>
    public TimeSpan GenerationTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How long the runner waits after an unload before it takes the next sample. Zero is allowed, a negative value is
    /// not. The default of 2 s is a guess to tune after real runs.
    /// </summary>
    public TimeSpan SettleDelay { get; init; } = TimeSpan.FromSeconds(2);
}
