namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// Settings for <see cref="LmStudioController"/>: which model to load, how, and how long each <c>lms</c> command may run.
/// </summary>
/// <remarks>
/// This record holds values only. <see cref="LmStudioController"/>'s constructor checks every rule below, so a bad
/// value fails when the controller is built, before any process starts.
/// </remarks>
public sealed record LmStudioOptions
{
    /// <summary>
    /// The model to load, passed to <c>lms load</c> and compared with each loaded model's identifier. It must match
    /// <c>^[A-Za-z0-9][A-Za-z0-9._@:/-]*\z</c>: no spaces, no quotes, and no leading "-", so it can never be read as a flag.
    /// </summary>
    public required string ModelKey { get; init; }

    /// <summary>
    /// The <c>--gpu</c> value: exactly "off", "max", or a number from 0 to 1 written with a dot, such as "0.5". These are
    /// the values <c>lms load --help</c> lists. Only "max" was run in the capture.
    /// </summary>
    public string Gpu { get; init; } = "max";

    /// <summary>The <c>--context-length</c> value. Must be greater than zero.</summary>
    public int ContextLength { get; init; } = 8192;

    /// <summary>The <c>lms</c> executable, by name or by path. Must not be empty.</summary>
    public string LmsCommand { get; init; } = "lms";

    /// <summary>How long <c>lms load</c> may run before it is killed and reported as a failure. Must be greater than zero.</summary>
    public TimeSpan LoadTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long <c>lms ps</c> and <c>lms unload</c> may each run before being killed. Must be greater than zero.</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(30);
}
