using System.Globalization;
using System.Text.RegularExpressions;

using PromptToPixels.Integrations.Processes;

namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// Loads and unloads a model in LM Studio through its command-line tool <c>lms</c>, and lists what is loaded.
/// </summary>
/// <remarks>
/// <para>
/// Every command runs through an <see cref="IProcessRunner"/>, so this class is tested with a fake runner and captured
/// <c>lms</c> output, and no test runs <c>lms</c>. The exit code decides whether a command succeeded, never text on
/// standard error: in the capture, <c>lms</c> wrote its success messages to standard error.
/// </para>
/// <para>
/// "Ready" means <c>lms load</c> exited with code 0 and the model is then listed by <c>lms ps --json</c>. Being listed
/// is not enough on its own, because the capture listed the model about 4 seconds before the load finished. The
/// <c>status</c> field is not used either, because it read "idle" while the load was still running. <c>lms ps</c> is
/// never run while a load is running: one such call in the capture failed with "Error: Model does not exist."
/// </para>
/// <para>
/// <c>-y</c> and <c>--yes</c> are never passed. <c>lms load --help</c> lists them as approving prompts and loading the
/// first matching model, so with a wrong key they could load the wrong model. The tradeoff: in the capture, a load with
/// an unknown key showed an interactive picker and did not exit, so a wrong key fails only when
/// <see cref="LmStudioOptions.LoadTimeout"/> is reached.
/// </para>
/// <para>
/// It implements <see cref="ILmStudioController"/>, the test seam for code that calls it.
/// </para>
/// </remarks>
public sealed partial class LmStudioController : ILmStudioController
{
    private readonly IProcessRunner _runner;
    private readonly LmStudioOptions _options;

    /// <summary>Creates a controller that runs <c>lms</c> through <paramref name="runner"/> with <paramref name="options"/>.</summary>
    /// <param name="runner">Starts the <c>lms</c> processes.</param>
    /// <param name="options">The model, load settings, and timeouts. Every rule in <see cref="LmStudioOptions"/> is checked here.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runner"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="LmStudioOptions.ModelKey"/>, <see cref="LmStudioOptions.Gpu"/>, or <see cref="LmStudioOptions.LmsCommand"/> breaks its rule. <see cref="ArgumentException.ParamName"/> is "options." plus the property name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="LmStudioOptions.ContextLength"/>, <see cref="LmStudioOptions.LoadTimeout"/>, or <see cref="LmStudioOptions.CommandTimeout"/> is zero or negative.</exception>
    public LmStudioController(IProcessRunner runner, LmStudioOptions options)
    {
        // Checked here, before any command can run, so a bad setting fails when the controller is built rather than
        // as a confusing lms error later.
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(options);
        Validate(options);

        _runner = runner;
        _options = options;
    }

    /// <summary>Runs <c>lms ps --json</c> and returns the loaded models.</summary>
    /// <param name="ct">Cancels the command. A running process is killed.</param>
    /// <returns>The loaded models, in the order <c>lms</c> listed them. Empty when nothing is loaded.</returns>
    /// <exception cref="LmStudioCommandException">The command timed out or exited with a non-zero code.</exception>
    /// <exception cref="FormatException">The command exited with code 0, but its output could not be parsed.</exception>
    public async Task<IReadOnlyList<LoadedModel>> GetLoadedModelsAsync(CancellationToken ct)
    {
        ProcessResult result = await RunCheckedAsync(
            ["ps", "--json"], _options.CommandTimeout, "Listing the loaded models failed.", ct).ConfigureAwait(false);

        // Not wrapped: a FormatException means lms exited cleanly but printed something the parser can't use, which is
        // a different problem from a command that failed.
        return LmsPsParser.Parse(result.StandardOutput);
    }

    /// <summary>
    /// Runs <c>lms load</c> for the configured model, waits for it to exit, and then checks that the model is listed.
    /// </summary>
    /// <param name="ct">Cancels the load. A running process is killed.</param>
    /// <returns>How long the load command ran, from the runner's result.</returns>
    /// <exception cref="LmStudioCommandException">
    /// The load timed out or exited with a non-zero code (no further command is run), the listing failed, or the load
    /// exited with code 0 but no listed model has the configured key as its identifier.
    /// </exception>
    /// <exception cref="FormatException">The listing exited with code 0, but its output could not be parsed.</exception>
    public async Task<TimeSpan> LoadModelAsync(CancellationToken ct)
    {
        // The context length is formatted with the invariant culture, so it is plain digits on every machine.
        string[] arguments =
        [
            "load",
            _options.ModelKey,
            "--gpu",
            _options.Gpu,
            "--context-length",
            _options.ContextLength.ToString(CultureInfo.InvariantCulture),
        ];

        ProcessResult load = await RunCheckedAsync(
            arguments, _options.LoadTimeout, "Loading the model failed.", ct).ConfigureAwait(false);

        // Listed only after the load command has exited: a listing taken during the load proves nothing (the model
        // appears early) and can fail outright.
        IReadOnlyList<LoadedModel> loaded = await GetLoadedModelsAsync(ct).ConfigureAwait(false);

        // Ordinal: an identifier that differs only in letter case is a different identifier, and is not guessed at.
        if (!loaded.Any(model => string.Equals(model.Identifier, _options.ModelKey, StringComparison.Ordinal)))
        {
            // Carries the load command's own result, so its output is in the message. The reason names what was listed.
            throw new LmStudioCommandException(
                $"The load command exited with code 0, but no listed model has the identifier \"{_options.ModelKey}\". Listed identifiers: {DescribeIdentifiers(loaded)}.",
                arguments,
                load);
        }

        return load.Duration;
    }

    /// <summary>
    /// Unloads every loaded model with <c>lms unload --all</c>, then checks that nothing is still listed.
    /// </summary>
    /// <param name="ct">Cancels the commands. A running process is killed.</param>
    /// <returns>How many models were listed before the unload. 0 when nothing was loaded, in which case no unload runs.</returns>
    /// <exception cref="LmStudioCommandException">
    /// A listing failed, the unload timed out or exited with a non-zero code, or models are still listed after it.
    /// </exception>
    /// <exception cref="FormatException">A listing exited with code 0, but its output could not be parsed.</exception>
    public async Task<int> UnloadAllAsync(CancellationToken ct)
    {
        // With nothing listed, the unload is skipped. How lms unload --all behaves with nothing loaded was not captured,
        // so the controller never relies on it.
        IReadOnlyList<LoadedModel> before = await GetLoadedModelsAsync(ct).ConfigureAwait(false);
        if (before.Count == 0)
        {
            return 0;
        }

        string[] arguments = ["unload", "--all"];
        ProcessResult unload = await RunCheckedAsync(
            arguments, _options.CommandTimeout, "Unloading all models failed.", ct).ConfigureAwait(false);

        // Exit code 0 is not taken on trust: the listing must be empty afterwards.
        IReadOnlyList<LoadedModel> after = await GetLoadedModelsAsync(ct).ConfigureAwait(false);
        if (after.Count > 0)
        {
            throw new LmStudioCommandException(
                $"The unload command exited with code 0, but models are still listed: {DescribeIdentifiers(after)}.",
                arguments,
                unload);
        }

        return before.Count;
    }

    // A model key: a letter or digit first, then letters, digits, and . _ @ : / -. No spaces or quotes, and no leading
    // "-", so the key can never be read as a flag. [0-9] rather than \d, so other scripts' digits don't count, and \z
    // rather than $, because $ also matches before a final newline.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._@:/-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ModelKeyPattern();

    // A GPU share from 0 to 1 written with a dot: 0, 1, 0 followed by a dot and digits, or 1 followed by a dot and
    // zeros. No sign, no exponent, no comma, and no bare leading or trailing dot.
    [GeneratedRegex(@"^(?:0(?:\.[0-9]+)?|1(?:\.0+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex GpuFractionPattern();

    // Checks every option rule. Each failure names "options." plus the property, so a test (or a log) shows which rule
    // fired. The ThrowIf helpers get that name from the argument expression; ModelKey and Gpu set it by hand to match.
    private static void Validate(LmStudioOptions options)
    {
        // A null key (possible only by bypassing "required") counts as not matching.
        if (options.ModelKey is null || !ModelKeyPattern().IsMatch(options.ModelKey))
        {
            throw new ArgumentException(
                $"ModelKey \"{options.ModelKey}\" is not a valid model key. It must start with a letter or digit and contain only letters, digits, and the characters . _ @ : / -.",
                $"{nameof(options)}.{nameof(LmStudioOptions.ModelKey)}");
        }

        // "off" and "max" are compared ordinally by the constant pattern, so "MAX" is rejected.
        bool gpuIsValid = options.Gpu is "off" or "max"
            || (options.Gpu is not null && GpuFractionPattern().IsMatch(options.Gpu));
        if (!gpuIsValid)
        {
            throw new ArgumentException(
                $"Gpu \"{options.Gpu}\" is not valid. It must be \"off\", \"max\", or a number from 0 to 1 written with a dot, such as \"0.5\".",
                $"{nameof(options)}.{nameof(LmStudioOptions.Gpu)}");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.ContextLength);
        ArgumentException.ThrowIfNullOrEmpty(options.LmsCommand);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.LoadTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.CommandTimeout, TimeSpan.Zero);
    }

    // Runs one lms command. A timeout or any exit code other than 0 throws, with the reason, the arguments, and the
    // result. Text on standard error alone is never treated as a failure.
    private async Task<ProcessResult> RunCheckedAsync(string[] arguments, TimeSpan timeout, string reason, CancellationToken ct)
    {
        ProcessResult result = await _runner.RunAsync(_options.LmsCommand, arguments, timeout, ct).ConfigureAwait(false);

        // A null exit code is not 0, so a result without one fails here too.
        if (result.TimedOut || result.ExitCode != 0)
        {
            throw new LmStudioCommandException(reason, arguments, result);
        }

        return result;
    }

    // The identifiers for a message, each quoted, or "none" for an empty list.
    private static string DescribeIdentifiers(IReadOnlyList<LoadedModel> models)
    {
        return models.Count == 0
            ? "none"
            : string.Join(", ", models.Select(model => $"\"{model.Identifier}\""));
    }
}
