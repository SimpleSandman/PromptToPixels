namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// One memory sample taken at a named step of a harness run. It becomes one CSV line.
/// </summary>
/// <remarks>
/// Memory values are whole bytes. They are stored as bytes, not GB, so threshold checks stay exact.
/// They are converted to GB only for display (see <see cref="Integrations.Units.ByteUnits"/>).
/// </remarks>
/// <param name="RunId">Identifies the harness run, so rows from several runs can share one file.</param>
/// <param name="Iteration">Which repetition of the step sequence produced this row.</param>
/// <param name="StepName">The step the sample belongs to, such as after /free or with the LLM loaded.</param>
/// <param name="TimestampUtc">When the sample was taken. The CSV writer normalizes it to UTC.</param>
/// <param name="DedicatedVramBytes">Dedicated GPU memory in use, from the Windows GPU counters.</param>
/// <param name="SharedVramBytes">Shared GPU memory in use (system RAM borrowed by the GPU).</param>
/// <param name="SystemRamBytes">System RAM in use.</param>
/// <param name="ComfyUiFreeVramBytes">Free VRAM as ComfyUI reports it, or null when ComfyUI wasn't queried at this step.</param>
/// <param name="Elapsed">How long the step took, or null for steps that only take a snapshot.</param>
/// <param name="Notes">Free-text notes. May contain commas, quotes, or newlines; the CSV writer quotes them.</param>
public sealed record MeasurementRow(
    string RunId,
    int Iteration,
    string StepName,
    DateTimeOffset TimestampUtc,
    long DedicatedVramBytes,
    long SharedVramBytes,
    long SystemRamBytes,
    long? ComfyUiFreeVramBytes,
    TimeSpan? Elapsed,
    string Notes);