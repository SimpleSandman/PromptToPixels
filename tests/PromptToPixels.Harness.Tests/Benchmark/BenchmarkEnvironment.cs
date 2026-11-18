using PromptToPixels.Harness.Measurements;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// The environment variables the benchmark test reads, and the rules that turn their values into
/// <see cref="BenchmarkSettings"/>.
/// </summary>
/// <remarks>
/// <para>
/// The hand script <c>scripts/run-gpu-handoff-benchmark.ps1</c> sets these five variables for its own process before it
/// starts the benchmark test. The names here and there must agree, and <c>HandScriptContractTests</c> checks that they do.
/// </para>
/// <para>
/// Nothing in this class reads the environment itself. The operating system check and the variable lookup are passed
/// in, so every rule is tested with plain values on any operating system, and no test has to set a variable.
/// </para>
/// <para>
/// The opt-in is strict on purpose: the test it guards loads and unloads models on the real GPU. Only the exact text
/// "1" turns it on. A value such as "true", " 1", or "1" with a line break after it leaves it off, so a value that got
/// there by accident does not start a GPU run.
/// </para>
/// </remarks>
public static class BenchmarkEnvironment
{
    /// <summary>The opt-in. The benchmark test runs only when this is exactly "1", and only on Windows.</summary>
    public const string OptInVariable = "PROMPTTOPIXELS_RUN_BENCHMARK";

    /// <summary>The forced failure. The run uses a warm-generation limit of zero only when this is exactly "1".</summary>
    public const string ForceFailureVariable = "PROMPTTOPIXELS_FORCE_FAILURE";

    /// <summary>Free text for the run's JSON file: the video driver.</summary>
    public const string DriverVariable = "PROMPTTOPIXELS_GPU_DRIVER";

    /// <summary>Free text for the run's JSON file: the LLM runtime's name.</summary>
    public const string RuntimeVariable = "PROMPTTOPIXELS_LLM_RUNTIME";

    /// <summary>Free text for the run's JSON file: the LLM runtime's version.</summary>
    public const string RuntimeVersionVariable = "PROMPTTOPIXELS_LLM_RUNTIME_VERSION";

    // The one value that turns a switch on.
    private const string On = "1";

    /// <summary>Tells whether the benchmark test may run.</summary>
    /// <param name="isWindows">Whether the code runs on Windows. The memory readers the run needs exist only there.</param>
    /// <param name="value">The opt-in variable's value, or null when it is not set.</param>
    /// <returns>True only when <paramref name="isWindows"/> is true and <paramref name="value"/> is exactly "1".</returns>
    public static bool IsEnabled(bool isWindows, string? value)
    {
        // Ordinal and untrimmed: " 1" and "1 " are not "1".
        return isWindows && string.Equals(value, On, StringComparison.Ordinal);
    }

    /// <summary>Reads the five variables through <paramref name="getVariable"/> and builds the settings.</summary>
    /// <param name="isWindows">Whether the code runs on Windows.</param>
    /// <param name="getVariable">Returns a variable's value by name, or null when it is not set, such as <see cref="Environment.GetEnvironmentVariable(string)"/>.</param>
    /// <returns>The settings. A text variable that is not set or empty gives <see cref="RunMetadata.NotRecorded"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="getVariable"/> is null.</exception>
    public static BenchmarkSettings Read(bool isWindows, Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(getVariable);

        return new BenchmarkSettings(
            Enabled: IsEnabled(isWindows, getVariable(OptInVariable)),
            // The same strict comparison as the opt-in. It does not depend on the operating system.
            ForcedFailure: string.Equals(getVariable(ForceFailureVariable), On, StringComparison.Ordinal),
            DriverVersion: TextOrNotRecorded(getVariable(DriverVariable)),
            LlmRuntime: TextOrNotRecorded(getVariable(RuntimeVariable)),
            LlmRuntimeVersion: TextOrNotRecorded(getVariable(RuntimeVersionVariable)));
    }

    // A text that is not set and a text that is empty both become "not recorded", so the JSON file never holds an empty
    // value whose meaning is unclear. Any other text is kept exactly as it is, spaces included.
    private static string TextOrNotRecorded(string? value)
    {
        return string.IsNullOrEmpty(value) ? RunMetadata.NotRecorded : value;
    }
}
