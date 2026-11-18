using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Thresholds;
using PromptToPixels.Integrations.ComfyUi;
using PromptToPixels.Integrations.Gpu;
using PromptToPixels.Integrations.LmStudio;
using PromptToPixels.Integrations.Processes;
using PromptToPixels.Integrations.SystemMemory;

using Xunit;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// The GPU handoff benchmark: one test that wires RoundTripRunner to the real ComfyUI, the real LM Studio, and the real
/// memory readers, writes the run's two files, and fails when the run did not pass.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: keeping the dangerous test thin and locked. This test loads and unloads models on a real GPU, so it
/// is guarded twice. It has the Benchmark category, which the everyday test command filters out, and it skips itself
/// unless it runs on Windows with the opt-in variable at exactly "1". Only the hand script
/// <c>scripts/run-gpu-handoff-benchmark.ps1</c> sets that variable. The test itself is wiring only: every rule it relies
/// on (the step order, the verdict, the file names, the opt-in, the forced failure) lives in a class that is tested
/// with fakes, so nothing here has to be believed without a test except the wiring.
/// </para>
/// <para>
/// The everyday test run never executes this test's body. The files of a run made by hand go to <c>artifacts/harness</c>
/// under the repository root, and no result of such a run is recorded in the repository.
/// </para>
/// </remarks>
public class GpuHandoffBenchmarkTests
{
    // Where ComfyUI listens on the development machine, from the project's environment record.
    private const string ComfyUiAddress = "http://127.0.0.1:8188/";

    // The key of the LM Studio model installed on the development machine, from the project's environment record.
    private const string ModelKey = "qwen/qwen3.5-9b";

    // Built from the constant, so the variable's name is written in one place only.
    private const string SkipReason =
        "Runs only on Windows when " + BenchmarkEnvironment.OptInVariable + " is exactly 1. "
        + "The hand script scripts/run-gpu-handoff-benchmark.ps1 sets it.";

    /// <summary>The skip condition xUnit reads by name through SkipUnless: Windows, and the opt-in variable at exactly "1".</summary>
    public static bool BenchmarkEnabled =>
        BenchmarkEnvironment.IsEnabled(
            OperatingSystem.IsWindows(),
            Environment.GetEnvironmentVariable(BenchmarkEnvironment.OptInVariable));

    // Proves, on the real machine, that one round trip stays inside the limits: it runs the runner against the real
    // dependencies, writes the run's CSV and JSON files, and only then asserts the verdict, so a failed run still leaves
    // its files behind as evidence.
    [Fact(Skip = SkipReason, SkipUnless = nameof(BenchmarkEnabled))]
    [Trait("Category", "Benchmark")]
    public async Task RoundTrip_OnTheRealMachine_StaysWithinThresholds()
    {
        // The settings the hand script passed through the environment, and the limits they ask for.
        BenchmarkSettings settings = BenchmarkEnvironment.Read(OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable);
        HarnessThresholds thresholds = BenchmarkThresholds.From(settings.ForcedFailure);

        // The committed workflow graph, copied next to the test binary by the Integrations project.
        string workflowJson = File.ReadAllText(TextToImageWorkflow.GetPath(AppContext.BaseDirectory));

        // The real dependencies. The two Windows readers come from their factories, so no Windows-only type is named
        // here and the platform analyzer has nothing to object to.
        using HttpClient httpClient = new() { BaseAddress = new Uri(ComfyUiAddress) };
        LmStudioOptions lmStudioOptions = new() { ModelKey = ModelKey };
        RoundTripRunner runner = new(
            new ComfyUiClient(httpClient),
            new LmStudioController(new SystemProcessRunner(), lmStudioOptions),
            new GpuMemoryReader(GpuCounterSources.CreateForCurrentPlatform()),
            SystemMemoryReaders.CreateForCurrentPlatform(),
            TimeProvider.System,
            (amount, ct) => Task.Delay(amount, ct));

        // The driver and runtime texts come from the settings. The two versions the runner fills start as "not
        // recorded". The model key and context length are the ones the controller loads with.
        RoundTripOptions options = new()
        {
            WorkflowJson = workflowJson,
            Thresholds = thresholds,
            Stack = new RunMetadata(
                DriverVersion: settings.DriverVersion,
                ComfyUiVersion: RunMetadata.NotRecorded,
                PyTorchVersion: RunMetadata.NotRecorded,
                LlmRuntime: settings.LlmRuntime,
                LlmRuntimeVersion: settings.LlmRuntimeVersion,
                ModelKey: lmStudioOptions.ModelKey,
                ContextLength: lmStudioOptions.ContextLength),
        };

        RoundTripResult result = await runner.RunAsync(options, TestContext.Current.CancellationToken);
        RunSummary summary = RoundTripVerdict.Summarize(result, thresholds, settings.ForcedFailure);

        // Written before the assertion, so the files exist for a failed run too.
        string outputFolder = Path.Combine(RepositoryRoot.Find(AppContext.BaseDirectory, File.Exists), "artifacts", "harness");
        RunFileWriter.Write(outputFolder, summary, result.Rows);

        // The message names what failed and holds no folder path.
        string violations = summary.Violations.Count == 0 ? "none" : string.Join(" | ", summary.Violations);
        string cleanupErrorType = result.CleanupError?.GetType().FullName ?? "none";
        Assert.True(
            summary.Passed,
            $"The round trip did not pass. Violations: {violations}. Error type: {summary.ErrorType ?? "none"}. Cleanup error type: {cleanupErrorType}.");
    }
}
