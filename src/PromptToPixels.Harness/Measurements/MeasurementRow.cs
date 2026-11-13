namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// One memory sample taken at a named step of a harness run. It becomes one CSV line.
/// </summary>
/// <remarks>
/// Iteration, the byte counts, and Elapsed are never negative. A negative value throws <see cref="ArgumentOutOfRangeException"/>
/// naming the field, from the constructor and from <c>with</c>, because it can only come from a bug in the code that
/// measured it. Null optional values mean "not measured" and are allowed.
/// Side effect: because the six checked properties are declared in the body, <c>ToString()</c> lists them after RunId,
/// StepName, TimestampUtc, and Notes, not in constructor order. Deconstruct, equality, and the CSV column order are unchanged.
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
    string Notes)
{
    // These six properties replace the ones the compiler would generate, so they can reject negative values. Each one
    // has two checks: the initializer covers the constructor (it writes the backing field directly and skips the init
    // accessor), and the init accessor covers `with` (which never runs the initializer).

    /// <summary>Which repetition of the step sequence produced this row. Never negative.</summary>
    public int Iteration
    {
        get;
        init => field = NonNegative.Require(value, nameof(Iteration));
    } = NonNegative.Require(Iteration, nameof(Iteration));

    /// <summary>Dedicated GPU memory in use, in bytes. Never negative.</summary>
    public long DedicatedVramBytes
    {
        get;
        init => field = NonNegative.Require(value, nameof(DedicatedVramBytes));
    } = NonNegative.Require(DedicatedVramBytes, nameof(DedicatedVramBytes));

    /// <summary>Shared GPU memory in use, in bytes. Never negative.</summary>
    public long SharedVramBytes
    {
        get;
        init => field = NonNegative.Require(value, nameof(SharedVramBytes));
    } = NonNegative.Require(SharedVramBytes, nameof(SharedVramBytes));

    /// <summary>System RAM in use, in bytes. Never negative.</summary>
    public long SystemRamBytes
    {
        get;
        init => field = NonNegative.Require(value, nameof(SystemRamBytes));
    } = NonNegative.Require(SystemRamBytes, nameof(SystemRamBytes));

    /// <summary>Free VRAM as ComfyUI reports it, in bytes, or null when not queried. Never negative.</summary>
    public long? ComfyUiFreeVramBytes
    {
        get;
        init => field = NonNegative.Require(value, nameof(ComfyUiFreeVramBytes));
    } = NonNegative.Require(ComfyUiFreeVramBytes, nameof(ComfyUiFreeVramBytes));

    /// <summary>How long the step took, or null for a snapshot. Never negative.</summary>
    public TimeSpan? Elapsed
    {
        get;
        init => field = NonNegative.Require(value, nameof(Elapsed));
    } = NonNegative.Require(Elapsed, nameof(Elapsed));
}