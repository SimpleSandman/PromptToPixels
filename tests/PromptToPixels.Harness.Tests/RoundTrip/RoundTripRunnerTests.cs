using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Tests.RoundTrip.Fakes;
using PromptToPixels.Harness.Thresholds;
using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RoundTripRunner with four fakes, a fake clock, and a fake delay: the argument checks, the order of every call,
/// what each row holds, the elapsed times, the capacity check, and what happens when a step fails.
/// </summary>
/// <remarks>
/// Interview angle: testing an orchestrator without the things it orchestrates. The runner drives a GPU, two model
/// runtimes, and a clock, and none of them exists here. Time comes from a fake clock that every fake moves by a fixed
/// amount, so each timestamp and elapsed time is an exact, known number and no test waits or depends on how fast the
/// machine is. All fakes write to one shared log, so a test can check the order of calls across all of them, which is
/// the real contract of the runner. Failures are returned, not thrown, so one theory can break each step in turn and
/// check the same things every time: the rows kept, the error instance, and exactly one unload afterwards.
/// </remarks>
public class RoundTripRunnerTests
{
    // The three calls of one sample, in the order the runner must make them.
    private static readonly string[] Sample = [CallNames.GpuRead, CallNames.MemoryRead, CallNames.Stats];

    // Every call of a full run, in order: 33 calls. Declared after Sample, which it is built from.
    private static readonly string[] FullRunCalls =
    [
        .. Sample,
        CallNames.UnloadAll, CallNames.Free, CallNames.Delay, .. Sample,
        CallNames.Submit, CallNames.Wait, .. Sample,
        CallNames.Submit, CallNames.Wait, .. Sample,
        CallNames.Free, CallNames.Delay, .. Sample,
        CallNames.Load, .. Sample,
        CallNames.UnloadAll, CallNames.Delay, .. Sample,
    ];

    // The default limit for dedicated memory after the free, 5.5 GB in bytes (5.5 x 1024^3), written as a literal so a
    // wrong default cannot pass by checking itself.
    private const long DefaultDedicatedAfterFreeLimit = 5_905_580_032;

    // The full run's calls up to and including the given occurrence of a method. An occurrence that is not in a full
    // run throws, so a typo in a test case cannot pass without checking anything.
    private static string[] CallsThrough(string method, int occurrence)
    {
        int seen = 0;
        for (int index = 0; index < FullRunCalls.Length; index++)
        {
            if (FullRunCalls[index] == method && ++seen == occurrence)
            {
                return FullRunCalls[..(index + 1)];
            }
        }

        throw new ArgumentException($"A full run does not call {method} {occurrence} times.", nameof(occurrence));
    }

    // The one row of a step. Fails when the step is missing or appears twice.
    private static MeasurementRow RowOf(RoundTripResult result, string step)
    {
        return Assert.Single(result.Rows, row => row.StepName == step);
    }

    // A moment on 2026-11-18 in the minute the standard scenario runs in.
    private static DateTimeOffset At(int second, int millisecond)
    {
        return new DateTimeOffset(2026, 11, 18, 12, 0, second, millisecond, TimeSpan.Zero);
    }

    // The scenario's options with one required value set to null. An unknown name throws.
    private static RoundTripOptions WithNull(RoundTripOptions options, string property)
    {
        return property switch
        {
            nameof(RoundTripOptions.WorkflowJson) => options with { WorkflowJson = null! },
            nameof(RoundTripOptions.Stack) => options with { Stack = null! },
            nameof(RoundTripOptions.Thresholds) => options with { Thresholds = null! },
            _ => throw new ArgumentException($"Unknown property {property}.", nameof(property)),
        };
    }

    // The scenario's options with one time value replaced. An unknown name throws.
    private static RoundTripOptions WithTime(RoundTripOptions options, string property, TimeSpan value)
    {
        return property switch
        {
            nameof(RoundTripOptions.PollInterval) => options with { PollInterval = value },
            nameof(RoundTripOptions.GenerationTimeout) => options with { GenerationTimeout = value },
            nameof(RoundTripOptions.SettleDelay) => options with { SettleDelay = value },
            _ => throw new ArgumentException($"Unknown property {property}.", nameof(property)),
        };
    }

    // Proves each of the six constructor arguments is checked: a null one is an ArgumentNullException naming it, so a
    // missing dependency fails when the runner is built and not in the middle of a run.
    [Theory]
    [InlineData("comfyUi")]
    [InlineData("lmStudio")]
    [InlineData("gpuMemory")]
    [InlineData("systemMemory")]
    [InlineData("timeProvider")]
    [InlineData("delay")]
    public void Constructor_NullArgument_ThrowsNamingTheParameter(string parameter)
    {
        RoundTripScenario scenario = new();

        // A name that matches none of the six passes no null, and the test then fails because nothing is thrown.
        Assert.Throws<ArgumentNullException>(parameter, () => new RoundTripRunner(
            parameter == "comfyUi" ? null! : scenario.ComfyUi,
            parameter == "lmStudio" ? null! : scenario.LmStudio,
            parameter == "gpuMemory" ? null! : scenario.GpuMemory,
            parameter == "systemMemory" ? null! : scenario.SystemMemory,
            parameter == "timeProvider" ? null! : scenario.Clock,
            parameter == "delay" ? null! : scenario.Delay.WaitAsync));
    }

    // Proves null options are an ArgumentNullException naming "options".
    [Fact]
    public async Task RunAsync_NullOptions_Throws()
    {
        RoundTripScenario scenario = new();

        await Assert.ThrowsAsync<ArgumentNullException>(
            "options",
            () => scenario.CreateRunner().RunAsync(null!, TestContext.Current.CancellationToken));
    }

    // Proves a null workflow, stack, or thresholds is an ArgumentException (not an ArgumentNullException) naming
    // "options", with a message that names the property, and that nothing was called: no model was touched.
    [Theory]
    [InlineData(nameof(RoundTripOptions.WorkflowJson))]
    [InlineData(nameof(RoundTripOptions.Stack))]
    [InlineData(nameof(RoundTripOptions.Thresholds))]
    public async Task RunAsync_NullRequiredOption_ThrowsAndCallsNothing(string property)
    {
        RoundTripScenario scenario = new();
        scenario.Options = WithNull(scenario.Options, property);

        ArgumentException ex = await Assert.ThrowsAsync<ArgumentException>(
            "options",
            () => scenario.RunAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith($"RoundTripOptions.{property} is null.", ex.Message);
        Assert.Empty(scenario.Log.Entries);
    }

    // Proves a poll interval or generation timeout of zero or less, and a negative settle delay, are an
    // ArgumentOutOfRangeException naming the property, and that nothing was called. The negative value is -1 tick, the
    // smallest step below zero.
    [Theory]
    [InlineData(nameof(RoundTripOptions.PollInterval), 0)]
    [InlineData(nameof(RoundTripOptions.PollInterval), -1)]
    [InlineData(nameof(RoundTripOptions.GenerationTimeout), 0)]
    [InlineData(nameof(RoundTripOptions.GenerationTimeout), -1)]
    [InlineData(nameof(RoundTripOptions.SettleDelay), -1)]
    public async Task RunAsync_TimeOptionOutOfRange_ThrowsAndCallsNothing(string property, long ticks)
    {
        RoundTripScenario scenario = new();
        scenario.Options = WithTime(scenario.Options, property, TimeSpan.FromTicks(ticks));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            property,
            () => scenario.RunAsync(TestContext.Current.CancellationToken));

        Assert.Empty(scenario.Log.Entries);
    }

    // Proves a settle delay of zero is allowed: the run completes with seven rows, and the delay function is still
    // called three times, each time for zero.
    [Fact]
    public async Task RunAsync_ZeroSettleDelay_CompletesAndDelaysForZero()
    {
        RoundTripScenario scenario = new();
        scenario.Options = scenario.Options with { SettleDelay = TimeSpan.Zero };

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Null(result.Error);
        Assert.Equal(7, result.Rows.Count);
        Assert.Equal([TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero], scenario.Delay.Requested);
    }

    // Proves both graphs are built before anything is called: a graph without the seed node throws WorkflowSeed's own
    // ArgumentException out of RunAsync, and the log is empty.
    [Fact]
    public async Task RunAsync_GraphWithoutSeedNode_ThrowsAndCallsNothing()
    {
        RoundTripScenario scenario = new();
        scenario.Options = scenario.Options with { WorkflowJson = """{"1":{"inputs":{"seed":1}}}""" };

        ArgumentException ex = await Assert.ThrowsAsync<ArgumentException>(
            "workflowJson",
            () => scenario.RunAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("The workflow has no node \"92\".", ex.Message);
        Assert.Empty(scenario.Log.Entries);
    }

    // Proves a full run returns the seven rows in run order, with no error, no cleanup error, and no skipped load.
    [Fact]
    public async Task RunAsync_FullRun_ReturnsSevenRowsInRunOrder()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(7, result.Rows.Count);
        Assert.Equal(RoundTripSteps.InRunOrder, result.Rows.Select(row => row.StepName));
        Assert.Null(result.Error);
        Assert.Null(result.CleanupError);
        Assert.False(result.LlmLoadSkipped);
    }

    // Proves the whole call sequence of a full run, across all fakes and the delay: 33 calls, each sample as GPU read,
    // memory read, stats. The log ending with the last sample also proves there is no cleanup call after a full run.
    [Fact]
    public async Task RunAsync_FullRun_CallsDependenciesInOrder()
    {
        RoundTripScenario scenario = new();

        await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(33, FullRunCalls.Length);
        Assert.Equal(FullRunCalls, scenario.Log.Methods);
    }

    // Proves the run id and start time come from the clock (the id drops the half second, the start time keeps it), and
    // that every row carries that run id, iteration 1, and empty notes.
    [Fact]
    public async Task RunAsync_FullRun_SetsRunIdStartAndRowIdentity()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal("20261118T120000Z", result.RunId);
        Assert.Equal(At(0, 500), result.StartedUtc);
        Assert.All(result.Rows, row =>
        {
            Assert.Equal("20261118T120000Z", row.RunId);
            Assert.Equal(1, row.Iteration);
            Assert.Equal(string.Empty, row.Notes);
        });
    }

    // Proves the two submissions carry the seeds taken from the start time: its Unix milliseconds for the cold
    // generation and one more for the warm one. The expected graphs are WorkflowSeed.Set's output for those two
    // literals, because only that, not a text layout, is what the runner promises.
    [Fact]
    public async Task RunAsync_FullRun_SubmitsColdAndWarmSeedGraphs()
    {
        RoundTripScenario scenario = new();

        await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                WorkflowSeed.Set(RoundTripScenario.Workflow, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, 1795003200500),
                WorkflowSeed.Set(RoundTripScenario.Workflow, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, 1795003200501),
            ],
            scenario.ComfyUi.SubmittedGraphs);
    }

    // Proves each row holds the four memory values of its own step's sample: dedicated and shared from the GPU reading,
    // system RAM from the memory reading's "in use" value, and ComfyUI's free VRAM from the one device. The expected
    // numbers are written out here, not read back from the fakes. Every number differs, so a value from another sample
    // or another field fails.
    [Fact]
    public async Task RunAsync_FullRun_EachRowHoldsItsOwnSample()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        (long Dedicated, long Shared, long SystemRam, long? ComfyUiFree)[] expected =
        [
            (1_000_000_011, 100_000_012, 16_000_000_013, 15_000_000_014),
            (1_100_000_021, 110_000_022, 16_100_000_023, 15_100_000_024),
            (9_000_000_031, 120_000_032, 16_200_000_033, 6_000_000_034),
            (9_100_000_041, 130_000_042, 16_300_000_043, 5_900_000_044),
            (5_000_000_051, 300_000_052, 16_400_000_053, 11_000_000_054),
            (12_000_000_061, 500_000_062, 16_500_000_063, 4_000_000_064),
            (5_200_000_071, 310_000_072, 16_600_000_073, 10_800_000_074),
        ];
        Assert.Equal(
            expected,
            result.Rows.Select(row => (row.DedicatedVramBytes, row.SharedVramBytes, row.SystemRamBytes, row.ComfyUiFreeVramBytes)));
    }

    // Proves the seven timestamps of the standard scenario. Each is the clock at the start of its sample: the stats
    // call moves the clock by 10 ms, so a timestamp read after the sample would be 10 ms later than these.
    [Fact]
    public async Task RunAsync_FullRun_TimestampsAreReadBeforeEachSample()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [At(0, 500), At(3, 810), At(27, 820), At(43, 830), At(46, 140), At(52, 150), At(55, 160)],
            result.Rows.Select(row => row.TimestampUtc));
    }

    // Proves start and baseline have no elapsed time: they are snapshots, although the baseline's unload and free took
    // 1.3 s on the clock.
    [Fact]
    public async Task RunAsync_FullRun_StartAndBaselineHaveNoElapsed()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Null(RowOf(result, RoundTripSteps.Start).Elapsed);
        Assert.Null(RowOf(result, RoundTripSteps.Baseline).Elapsed);
    }

    // Proves a generation's elapsed time runs from before the submit to after the wait: 0.5 s + 23.5 s = 24 s cold and
    // 0.5 s + 15.5 s = 16 s warm. The 10 ms of the sample that follows is not in it.
    [Fact]
    public async Task RunAsync_FullRun_GenerationElapsedCoversSubmitAndWait()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromSeconds(24), RowOf(result, RoundTripSteps.GenerateCold).Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(16), RowOf(result, RoundTripSteps.GenerateWarm).Elapsed);
    }

    // Proves the elapsed time of after_free is the free call alone (300 ms) and that of llm_ejected the unload call
    // alone (1 s). With the 2 s settle delay included they would read 2.3 s and 3 s.
    [Fact]
    public async Task RunAsync_FullRun_FreeAndEjectElapsedExcludeTheDelay()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromMilliseconds(300), RowOf(result, RoundTripSteps.AfterFree).Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(1), RowOf(result, RoundTripSteps.LlmEjected).Elapsed);
    }

    // Proves the elapsed time of llm_loaded is the duration the load call returned (4.72 s), not a clock difference:
    // the clock moved 6 s during the call.
    [Fact]
    public async Task RunAsync_FullRun_LoadElapsedIsTheReturnedDuration()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromMilliseconds(4_720), RowOf(result, RoundTripSteps.LlmLoaded).Elapsed);
    }

    // Proves the poll interval and generation timeout from the options reach both waits, with values that are not the
    // defaults.
    [Fact]
    public async Task RunAsync_CustomPollIntervalAndTimeout_ReachBothWaits()
    {
        RoundTripScenario scenario = new();
        TimeSpan pollInterval = TimeSpan.FromMilliseconds(40);
        TimeSpan timeout = TimeSpan.FromSeconds(7);
        scenario.Options = scenario.Options with { PollInterval = pollInterval, GenerationTimeout = timeout };

        await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [(pollInterval, timeout), (pollInterval, timeout)],
            scenario.ComfyUi.Waits.Select(wait => (wait.PollInterval, wait.Timeout)));
    }

    // Proves the settle delay from the options reaches all three delays, with a value that is not the default.
    [Fact]
    public async Task RunAsync_CustomSettleDelay_ReachesAllThreeDelays()
    {
        RoundTripScenario scenario = new();
        TimeSpan settleDelay = TimeSpan.FromMilliseconds(750);
        scenario.Options = scenario.Options with { SettleDelay = settleDelay };

        await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal([settleDelay, settleDelay, settleDelay], scenario.Delay.Requested);
    }

    // Proves the result's stack takes the ComfyUI and PyTorch versions from the first stats call (the fake's versions
    // carry the sample number) and keeps the other five fields from the options.
    [Fact]
    public async Task RunAsync_FullRun_StackTakesVersionsFromTheFirstStats()
    {
        RoundTripScenario scenario = new();

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            new RunMetadata(
                DriverVersion: "test-driver 1.0",
                ComfyUiVersion: "comfyui-version-1",
                PyTorchVersion: "pytorch-version-1",
                LlmRuntime: "test-runtime",
                LlmRuntimeVersion: "2.0",
                ModelKey: "test/model",
                ContextLength: 4096),
            result.Stack);
    }

    // Proves the token passed to RunAsync reaches every call that takes one, the three delays included: all 19 of the
    // 33 calls (the 14 memory reads take none). The token is one this test made, so it equals no other token.
    [Fact]
    public async Task RunAsync_FullRun_PassesTheTokenToEveryCall()
    {
        RoundTripScenario scenario = new();
        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        CancellationToken token = source.Token;

        await scenario.RunAsync(token);

        CancellationToken?[] recorded = [.. scenario.Log.Entries.Where(entry => entry.Token is not null).Select(entry => entry.Token)];
        Assert.Equal(19, recorded.Length);
        Assert.All(recorded, one => Assert.Equal(token, one));
    }

    // Proves each wait is for the prompt its own submit returned: the fake hands out "prompt-1" and "prompt-2", and the
    // two waits ask for them in that order. A runner that waited twice for the first prompt would fail here.
    [Fact]
    public async Task RunAsync_FullRun_EachWaitGetsItsOwnPromptId()
    {
        RoundTripScenario scenario = new();

        await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["prompt-1", "prompt-2"], scenario.ComfyUi.Waits.Select(wait => wait.PromptId));
    }

    // Proves the capacity limit is inclusive: with the fifth sample's dedicated memory exactly at the default limit,
    // the run goes on, loads the LLM, and returns seven rows.
    [Fact]
    public async Task RunAsync_DedicatedAfterFreeAtLimit_LoadsTheLlm()
    {
        RoundTripScenario scenario = new();
        scenario.GpuMemory.SetDedicated(sample: 5, DefaultDedicatedAfterFreeLimit);

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(7, result.Rows.Count);
        Assert.False(result.LlmLoadSkipped);
        Assert.Contains(CallNames.Load, scenario.Log.Methods);
    }

    // Proves one byte over the limit ends the run after the fifth row as a skipped load, not as an error: no load, no
    // second unload, no cleanup call, and the log ends with the fifth sample.
    [Fact]
    public async Task RunAsync_DedicatedAfterFreeOneByteOver_SkipsTheLoad()
    {
        RoundTripScenario scenario = new();
        scenario.GpuMemory.SetDedicated(sample: 5, DefaultDedicatedAfterFreeLimit + 1);

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, result.Rows.Count);
        Assert.True(result.LlmLoadSkipped);
        Assert.Null(result.Error);
        Assert.Null(result.CleanupError);
        Assert.DoesNotContain(CallNames.Load, scenario.Log.Methods);
        Assert.Single(scenario.Log.Methods, method => method == CallNames.UnloadAll);
        Assert.Equal(CallsThrough(CallNames.Stats, 5), scenario.Log.Methods);
    }

    // Proves the limit in the options decides, not the default: the standard fifth sample (5,000,000,051 bytes) is
    // under the default limit, and a limit one byte below it skips the load.
    [Fact]
    public async Task RunAsync_LowerLimitInOptions_Decides()
    {
        RoundTripScenario scenario = new();
        scenario.Options = scenario.Options with
        {
            Thresholds = HarnessThresholds.Default with { MaxDedicatedAfterFreeBytes = 5_000_000_050 },
        };

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, result.Rows.Count);
        Assert.True(result.LlmLoadSkipped);
        Assert.DoesNotContain(CallNames.Load, scenario.Log.Methods);
    }

    // Proves what a failing step does, for eleven different calls: RunAsync returns instead of throwing, the rows
    // finished before the failure are kept, Error is the thrown instance, the load does not count as skipped, the
    // cleanup worked, and the log is the full run's calls up to the failing one followed by exactly one unload.
    [Theory]
    [InlineData(CallNames.GpuRead, 1, 0)]
    [InlineData(CallNames.UnloadAll, 1, 1)]
    [InlineData(CallNames.Free, 1, 1)]
    [InlineData(CallNames.Submit, 1, 2)]
    [InlineData(CallNames.Wait, 1, 2)]
    [InlineData(CallNames.Stats, 3, 2)]
    [InlineData(CallNames.Wait, 2, 3)]
    [InlineData(CallNames.Free, 2, 4)]
    [InlineData(CallNames.MemoryRead, 5, 4)]
    [InlineData(CallNames.Load, 1, 5)]
    [InlineData(CallNames.UnloadAll, 2, 6)]
    public async Task RunAsync_StepThrows_ReturnsTheErrorAndUnloadsOnce(string failingCall, int occurrence, int rowsKept)
    {
        RoundTripScenario scenario = new();
        InvalidOperationException thrown = new("planned failure");
        scenario.Log.ThrowOn(failingCall, occurrence, thrown);

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(rowsKept, result.Rows.Count);
        Assert.Same(thrown, result.Error);
        Assert.False(result.LlmLoadSkipped);
        Assert.Null(result.CleanupError);
        Assert.Equal([.. CallsThrough(failingCall, occurrence), CallNames.UnloadAll], scenario.Log.Methods);
    }

    // Proves the unload after a failed run gets CancellationToken.None, while the run itself used another token. A
    // cancelled run token must not stop the cleanup.
    [Fact]
    public async Task RunAsync_StepThrows_CleanupGetsCancellationTokenNone()
    {
        RoundTripScenario scenario = new();
        scenario.Log.ThrowOn(CallNames.Load, 1, new InvalidOperationException("planned failure"));
        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        CancellationToken token = source.Token;

        await scenario.RunAsync(token);

        CallEntry[] unloads = [.. scenario.Log.Entries.Where(entry => entry.Method == CallNames.UnloadAll)];
        Assert.Equal(2, unloads.Length);
        Assert.NotEqual(CancellationToken.None, token);
        Assert.Equal(token, unloads[0].Token);
        Assert.Equal(CancellationToken.None, unloads[1].Token);
        Assert.Same(unloads[1], scenario.Log.Entries[^1]);
    }

    // Proves a failing cleanup never hides the first failure: Error is the load's exception and CleanupError the
    // exception of the unload that followed it (the second unload of the run).
    [Fact]
    public async Task RunAsync_LoadAndCleanupThrow_KeepsBothExceptions()
    {
        RoundTripScenario scenario = new();
        InvalidOperationException loadFailure = new("planned load failure");
        InvalidOperationException cleanupFailure = new("planned cleanup failure");
        scenario.Log.ThrowOn(CallNames.Load, 1, loadFailure);
        scenario.Log.ThrowOn(CallNames.UnloadAll, 2, cleanupFailure);

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Same(loadFailure, result.Error);
        Assert.Same(cleanupFailure, result.CleanupError);
    }

    // Proves a cancellation is treated like any other failure: the OperationCanceledException from the first wait is
    // returned in Error, not thrown, the two rows before it are kept, and the cleanup unload still ran.
    [Fact]
    public async Task RunAsync_WaitIsCancelled_ReturnsTheCancellationAsError()
    {
        RoundTripScenario scenario = new();
        OperationCanceledException cancelled = new("planned cancellation");
        scenario.Log.ThrowOn(CallNames.Wait, 1, cancelled);

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Same(cancelled, result.Error);
        Assert.Equal(2, result.Rows.Count);
        Assert.Null(result.CleanupError);
        Assert.Equal([.. CallsThrough(CallNames.Wait, 1), CallNames.UnloadAll], scenario.Log.Methods);
    }

    // Proves a sample needs exactly one ComfyUI device: with two in the first stats, the run ends with an
    // InvalidOperationException whose message names the count, and no row was built.
    [Fact]
    public async Task RunAsync_TwoDevicesInFirstStats_ReturnsInvalidOperation()
    {
        RoundTripScenario scenario = new();
        GpuDevice device = new("test-device", 17_000_000_000, 15_000_000_000);
        scenario.ComfyUi.SetStats(sample: 1, new SystemStats("comfyui-version-1", "pytorch-version-1", [device, device]));

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        InvalidOperationException error = Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Equal("ComfyUI reported 2 devices. Exactly one is required.", error.Message);
        Assert.Empty(result.Rows);
    }

    // Proves a run that fails before its first sample is complete returns the stack it was given, unchanged: the same
    // instance, with the two versions still not recorded.
    [Fact]
    public async Task RunAsync_FirstGpuReadThrows_StackIsUnchanged()
    {
        RoundTripScenario scenario = new();
        scenario.Log.ThrowOn(CallNames.GpuRead, 1, new InvalidOperationException("planned failure"));

        RoundTripResult result = await scenario.RunAsync(TestContext.Current.CancellationToken);

        Assert.Same(scenario.Options.Stack, result.Stack);
    }
}
