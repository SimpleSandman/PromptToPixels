using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Integrations.ComfyUi;
using PromptToPixels.Integrations.Gpu;
using PromptToPixels.Integrations.SystemMemory;

namespace PromptToPixels.Harness.Tests.RoundTrip.Fakes;

/// <summary>
/// The standard scenario for the runner tests: a fake clock, one shared call log, the four fakes, the fake delay, and
/// the options of a run. A test builds one, changes what it needs, and runs it.
/// </summary>
/// <remarks>
/// <para>
/// The clock starts at 2026-11-18T12:00:00.500Z. The half second is there on purpose: the run id drops it and the seed
/// keeps it. Each call moves the clock by a fixed amount:
/// </para>
/// <list type="bullet">
/// <item>system stats 10 ms, unload all 1 s, free 300 ms, submit 500 ms</item>
/// <item>wait 23.5 s the first time and 15.5 s the second</item>
/// <item>load 6 s, while it returns 4.72 s</item>
/// <item>the delay by the amount it was asked for, and the two memory reads by nothing</item>
/// </list>
/// <para>
/// With these amounts every timestamp and elapsed time of a full run is a known, exact value, and no two of them agree
/// by accident: the stats call's 10 ms shows whether a timestamp was read before or after the sample, and the load's two
/// durations show which one a row holds.
/// </para>
/// <para>
/// The seven samples each have their own numbers. The last digit of a number names its field (1 dedicated, 2 shared,
/// 3 system RAM in use, 4 ComfyUI free VRAM) and the digit before it names the sample, so a value in the wrong row or
/// the wrong column is easy to spot. The fifth sample's dedicated memory is under 5.5 GB, so the LLM load runs.
/// </para>
/// </remarks>
internal sealed class RoundTripScenario
{
    /// <summary>A graph with the seed node and nothing else. The runner only needs the seed input to be there.</summary>
    public const string Workflow = """{"92":{"inputs":{"seed":1},"class_type":"SeedNode"}}""";

    /// <summary>Where the clock starts.</summary>
    public static readonly DateTimeOffset Start = new(2026, 11, 18, 12, 0, 0, 500, TimeSpan.Zero);

    // The total physical memory every system memory reading reports. The "in use" value below is what a row records.
    private const long TotalRamBytes = 64_000_000_000;

    // The total VRAM every stats answer reports. A row records only the free value.
    private const long TotalVramBytes = 17_000_000_000;

    // Dedicated and shared GPU memory for samples 1 to 7.
    private static readonly (long Dedicated, long Shared)[] GpuValues =
    [
        (1_000_000_011, 100_000_012),
        (1_100_000_021, 110_000_022),
        (9_000_000_031, 120_000_032),
        (9_100_000_041, 130_000_042),
        (5_000_000_051, 300_000_052),
        (12_000_000_061, 500_000_062),
        (5_200_000_071, 310_000_072),
    ];

    // System RAM in use for samples 1 to 7.
    private static readonly long[] UsedRamValues =
    [
        16_000_000_013,
        16_100_000_023,
        16_200_000_033,
        16_300_000_043,
        16_400_000_053,
        16_500_000_063,
        16_600_000_073,
    ];

    // ComfyUI's free VRAM for samples 1 to 7.
    private static readonly long[] ComfyUiFreeValues =
    [
        15_000_000_014,
        15_100_000_024,
        6_000_000_034,
        5_900_000_044,
        11_000_000_054,
        4_000_000_064,
        10_800_000_074,
    ];

    /// <summary>Builds the standard scenario. Nothing has been called yet and the log is empty.</summary>
    public RoundTripScenario()
    {
        Clock = new FakeTimeProvider(Start);
        Log = new CallLog();

        ComfyUi = new FakeComfyUiClient(Log, Clock, ComfyUiFreeValues.Select(StatsFor))
        {
            StatsDuration = TimeSpan.FromMilliseconds(10),
            FreeDuration = TimeSpan.FromMilliseconds(300),
            SubmitDuration = TimeSpan.FromMilliseconds(500),
            WaitDurations = [TimeSpan.FromMilliseconds(23_500), TimeSpan.FromMilliseconds(15_500)],
        };

        LmStudio = new FakeLmStudioController(Log, Clock)
        {
            LoadDuration = TimeSpan.FromSeconds(6),
            ReportedLoadTime = TimeSpan.FromMilliseconds(4_720),
            UnloadDuration = TimeSpan.FromSeconds(1),
        };

        // The LUID is not used by the runner. Any value will do.
        GpuMemory = new FakeGpuMemoryReader(
            Log,
            GpuValues.Select(value => new GpuMemoryReading(new GpuLuid(0, 1), value.Dedicated, value.Shared)));

        SystemMemory = new FakeSystemMemoryReader(
            Log,
            UsedRamValues.Select(used => new SystemMemoryReading(TotalRamBytes, TotalRamBytes - used)));

        Delay = new FakeDelay(Log, Clock);

        // The two versions the runner fills hold "not recorded" here, so a test can see them replaced or left alone.
        Options = new RoundTripOptions
        {
            WorkflowJson = Workflow,
            Stack = new RunMetadata(
                DriverVersion: "test-driver 1.0",
                ComfyUiVersion: RunMetadata.NotRecorded,
                PyTorchVersion: RunMetadata.NotRecorded,
                LlmRuntime: "test-runtime",
                LlmRuntimeVersion: "2.0",
                ModelKey: "test/model",
                ContextLength: 4096),
        };
    }

    /// <summary>The shared fake clock. It is also the runner's <see cref="TimeProvider"/>.</summary>
    public FakeTimeProvider Clock { get; }

    /// <summary>The one log every fake writes to.</summary>
    public CallLog Log { get; }

    public FakeComfyUiClient ComfyUi { get; }

    public FakeLmStudioController LmStudio { get; }

    public FakeGpuMemoryReader GpuMemory { get; }

    public FakeSystemMemoryReader SystemMemory { get; }

    public FakeDelay Delay { get; }

    /// <summary>The options <see cref="RunAsync"/> passes. A test replaces them with a changed copy.</summary>
    public RoundTripOptions Options { get; set; }

    /// <summary>Builds a runner over the fakes, the fake clock, and the fake delay.</summary>
    public RoundTripRunner CreateRunner()
    {
        return new RoundTripRunner(ComfyUi, LmStudio, GpuMemory, SystemMemory, Clock, Delay.WaitAsync);
    }

    /// <summary>Runs a new runner once with <see cref="Options"/>.</summary>
    public Task<RoundTripResult> RunAsync(CancellationToken ct)
    {
        return CreateRunner().RunAsync(Options, ct);
    }

    /// <summary>
    /// The stats one sample returns: one device with the given free VRAM, and versions that carry the sample number,
    /// so a test can tell which stats call a version came from.
    /// </summary>
    public static SystemStats StatsFor(long freeVramBytes, int index)
    {
        int sample = index + 1;
        return new SystemStats(
            ComfyUiVersion: $"comfyui-version-{sample}",
            PyTorchVersion: $"pytorch-version-{sample}",
            Devices: [new GpuDevice("test-device", TotalVramBytes, freeVramBytes)]);
    }
}
