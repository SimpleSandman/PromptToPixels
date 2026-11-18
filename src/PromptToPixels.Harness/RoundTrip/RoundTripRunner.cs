using System.Globalization;

using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.Thresholds;
using PromptToPixels.Integrations.ComfyUi;
using PromptToPixels.Integrations.Gpu;
using PromptToPixels.Integrations.LmStudio;
using PromptToPixels.Integrations.SystemMemory;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Drives one GPU round trip and measures it: two image generations, a free, an LLM load, and an eject, with a memory
/// sample after each step.
/// </summary>
/// <remarks>
/// <para>
/// The steps, in order, with the row each one adds (names from <see cref="RoundTripSteps"/>):
/// </para>
/// <list type="number">
/// <item>Sample: <c>start</c>.</item>
/// <item>Unload every LLM, free ComfyUI's memory, wait, sample: <c>baseline</c>.</item>
/// <item>Submit the graph with the cold seed, wait for it, sample: <c>generate_cold</c>.</item>
/// <item>The same with the warm seed: <c>generate_warm</c>.</item>
/// <item>Free ComfyUI's memory, wait, sample: <c>after_free</c>.</item>
/// <item>Capacity check: if dedicated memory in that row is over its limit, the run ends here, on purpose.</item>
/// <item>Load the LLM, sample at once: <c>llm_loaded</c>.</item>
/// <item>Unload every LLM, wait, sample: <c>llm_ejected</c>.</item>
/// </list>
/// <para>
/// Everything the runner touches comes in through the constructor: four interfaces, a <see cref="TimeProvider"/>, and a
/// delay function. It never reads the system clock, starts a stopwatch, or waits by itself, and it does no file I/O. So
/// a test with fakes and a fake clock runs the whole sequence without waiting and gets exact times.
/// </para>
/// <para>
/// A run returns its outcome instead of throwing. From the first sample on, an exception ends the run and is returned
/// in <see cref="RoundTripResult.Error"/> together with the rows finished so far, so the caller can still write them to
/// the run's files. Only a bad argument throws: nothing has been measured yet at that point.
/// </para>
/// </remarks>
public sealed class RoundTripRunner
{
    // One run is one pass through the steps, so every row belongs to iteration 1.
    private const int Iteration = 1;

    private readonly IComfyUiClient _comfyUi;
    private readonly ILmStudioController _lmStudio;
    private readonly IGpuMemoryReader _gpuMemory;
    private readonly ISystemMemoryReader _systemMemory;
    private readonly TimeProvider _timeProvider;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    /// <summary>Creates a runner over the six things a run needs.</summary>
    /// <param name="comfyUi">Submits the workflow, waits for it, frees memory, and reads the system stats.</param>
    /// <param name="lmStudio">Loads and unloads the LLM.</param>
    /// <param name="gpuMemory">Reads dedicated and shared GPU memory.</param>
    /// <param name="systemMemory">Reads system RAM.</param>
    /// <param name="timeProvider">The only source of time: the start time, each row's timestamp, and the elapsed times.</param>
    /// <param name="delay">The only way the runner waits. It gets the time to wait and the run's cancellation token.</param>
    /// <exception cref="ArgumentNullException">An argument is null. The exception names it.</exception>
    public RoundTripRunner(
        IComfyUiClient comfyUi,
        ILmStudioController lmStudio,
        IGpuMemoryReader gpuMemory,
        ISystemMemoryReader systemMemory,
        TimeProvider timeProvider,
        Func<TimeSpan, CancellationToken, Task> delay)
    {
        // Checked here, so a missing dependency fails when the runner is built, not in the middle of a run with models
        // already loaded.
        ArgumentNullException.ThrowIfNull(comfyUi);
        ArgumentNullException.ThrowIfNull(lmStudio);
        ArgumentNullException.ThrowIfNull(gpuMemory);
        ArgumentNullException.ThrowIfNull(systemMemory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(delay);

        _comfyUi = comfyUi;
        _lmStudio = lmStudio;
        _gpuMemory = gpuMemory;
        _systemMemory = systemMemory;
        _timeProvider = timeProvider;
        _delay = delay;
    }

    /// <summary>Runs the round trip once and returns what it measured and how it ended.</summary>
    /// <param name="options">The workflow, the stack to record, the limits, and the time values.</param>
    /// <param name="ct">Passed to every call and every wait of the steps. The unload after a failed run does not use it.</param>
    /// <returns>
    /// The result. A full run has seven rows. A run that failed has the rows finished before the failure and the
    /// exception in <see cref="RoundTripResult.Error"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="RoundTripOptions.WorkflowJson"/>, <see cref="RoundTripOptions.Stack"/>, or
    /// <see cref="RoundTripOptions.Thresholds"/> is null (<see cref="ArgumentException.ParamName"/> is "options"), or
    /// <see cref="Integrations.ComfyUi.WorkflowSeed.Set"/> refused the workflow graph.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="RoundTripOptions.PollInterval"/> or <see cref="RoundTripOptions.GenerationTimeout"/> is zero or
    /// negative, or <see cref="RoundTripOptions.SettleDelay"/> is negative. <see cref="ArgumentException.ParamName"/> is
    /// the property name.
    /// </exception>
    public async Task<RoundTripResult> RunAsync(RoundTripOptions options, CancellationToken ct)
    {
        // Every check runs before anything is called, so a bad option never leaves a model loaded or unloaded.
        Validate(options);

        // One clock reading gives both the start time and the run id, so the two can never name different seconds.
        DateTimeOffset startedUtc = _timeProvider.GetUtcNow();
        string runId = RunId.FromUtc(startedUtc);

        // Each submission gets its own seed, taken from the start time, so two runs and the two generations of one run
        // never submit the same graph. Both graphs are built before the first call: a graph without the seed input
        // throws here, with nothing started. That exception is not caught.
        long coldSeed = startedUtc.ToUnixTimeMilliseconds();
        string coldGraph = WorkflowSeed.Set(
            options.WorkflowJson, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, coldSeed);
        string warmGraph = WorkflowSeed.Set(
            options.WorkflowJson, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, coldSeed + 1);

        List<MeasurementRow> rows = [];
        RunMetadata stack = options.Stack;
        bool llmLoadSkipped = false;
        Exception? error = null;

        try
        {
            // Step 1. The first sample also gives the two versions for the stack. They are taken only once the sample
            // is complete, so a run that fails inside it keeps the stack it was given.
            Sample start = await SampleAsync(runId, RoundTripSteps.Start, elapsed: null, ct).ConfigureAwait(false);
            rows.Add(start.Row);
            stack = stack with
            {
                ComfyUiVersion = start.Stats.ComfyUiVersion,
                PyTorchVersion = start.Stats.PyTorchVersion,
            };

            // Step 2. Both runtimes are emptied, so the baseline does not depend on what was loaded before the run.
            // No elapsed time: this step only prepares the run.
            await _lmStudio.UnloadAllAsync(ct).ConfigureAwait(false);
            await _comfyUi.FreeAsync(ct).ConfigureAwait(false);
            await _delay(options.SettleDelay, ct).ConfigureAwait(false);
            Sample baseline = await SampleAsync(runId, RoundTripSteps.Baseline, elapsed: null, ct).ConfigureAwait(false);
            rows.Add(baseline.Row);

            // Steps 3 and 4. The first generation follows a free, the second follows the first.
            rows.Add(await GenerateAsync(runId, RoundTripSteps.GenerateCold, coldGraph, options, ct).ConfigureAwait(false));
            rows.Add(await GenerateAsync(runId, RoundTripSteps.GenerateWarm, warmGraph, options, ct).ConfigureAwait(false));

            // Step 5. The elapsed time covers the free call only. The settle wait and the sample are not part of it.
            long freeStart = _timeProvider.GetTimestamp();
            await _comfyUi.FreeAsync(ct).ConfigureAwait(false);
            TimeSpan freeElapsed = _timeProvider.GetElapsedTime(freeStart);
            await _delay(options.SettleDelay, ct).ConfigureAwait(false);
            Sample afterFree = await SampleAsync(runId, RoundTripSteps.AfterFree, freeElapsed, ct).ConfigureAwait(false);
            rows.Add(afterFree.Row);

            // Step 6. With dedicated memory over its limit after the free, the LLM is not loaded on top of it. The run
            // ends here as a skipped load, not as an error, and nothing more is called.
            if (DedicatedAfterFreeIsOverLimit(rows, options.Thresholds))
            {
                llmLoadSkipped = true;
            }
            else
            {
                // Step 7. The elapsed time is the duration the load call returned, not a clock difference, so it does
                // not include whatever the controller does around the load itself. No settle wait: the sample is taken
                // at once.
                TimeSpan loadTime = await _lmStudio.LoadModelAsync(ct).ConfigureAwait(false);
                Sample llmLoaded = await SampleAsync(runId, RoundTripSteps.LlmLoaded, loadTime, ct).ConfigureAwait(false);
                rows.Add(llmLoaded.Row);

                // Step 8. As in step 5, the elapsed time covers the unload call only.
                long ejectStart = _timeProvider.GetTimestamp();
                await _lmStudio.UnloadAllAsync(ct).ConfigureAwait(false);
                TimeSpan ejectElapsed = _timeProvider.GetElapsedTime(ejectStart);
                await _delay(options.SettleDelay, ct).ConfigureAwait(false);
                Sample llmEjected = await SampleAsync(runId, RoundTripSteps.LlmEjected, ejectElapsed, ct).ConfigureAwait(false);
                rows.Add(llmEjected.Row);
            }
        }
        catch (Exception ex)
        {
            // Every exception, a cancellation included, ends the run and is handed back as it was thrown. The rows
            // finished so far are kept, so the caller can still write them.
            error = ex;
        }

        Exception? cleanupError = null;
        if (error is not null)
        {
            // A failed run may have stopped with the LLM loaded, so it is unloaded once. CancellationToken.None, because
            // the run's own token may be what ended the run, and a cancelled token would stop this unload as well. A
            // failure here is reported next to the first error and never replaces it.
            try
            {
                await _lmStudio.UnloadAllAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                cleanupError = ex;
            }
        }

        return new RoundTripResult(runId, startedUtc, stack, rows, llmLoadSkipped, error, cleanupError);
    }

    // Checks the options in a fixed order: the object, the three references, then the three times. Each failure names
    // what was wrong, and nothing has been called yet.
    private static void Validate(RoundTripOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RequireNotNull(options.WorkflowJson, nameof(RoundTripOptions.WorkflowJson));
        RequireNotNull(options.Stack, nameof(RoundTripOptions.Stack));
        RequireNotNull(options.Thresholds, nameof(RoundTripOptions.Thresholds));

        // The parameter name is given by hand, so it is the bare property name. A zero poll interval or timeout is
        // refused by the wait itself, but only after a generation was submitted, so it is refused here first.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
            options.PollInterval, TimeSpan.Zero, nameof(RoundTripOptions.PollInterval));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
            options.GenerationTimeout, TimeSpan.Zero, nameof(RoundTripOptions.GenerationTimeout));

        // Zero is allowed: it means "sample right after the unload".
        ArgumentOutOfRangeException.ThrowIfLessThan(
            options.SettleDelay, TimeSpan.Zero, nameof(RoundTripOptions.SettleDelay));
    }

    // A required option that is null names the record and the property, with "options" as the parameter. A plain
    // ArgumentException, because the argument itself was passed and one of its values is missing.
    private static void RequireNotNull(object? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentException($"RoundTripOptions.{propertyName} is null.", "options");
        }
    }

    // Takes one sample and builds its row. The clock is read first, so the timestamp is the moment the sample started
    // and not the moment its last read returned. The three reads always run in the same order, GPU, system RAM, then
    // ComfyUI, so every row is taken the same way.
    private async Task<Sample> SampleAsync(string runId, string stepName, TimeSpan? elapsed, CancellationToken ct)
    {
        DateTimeOffset timestampUtc = _timeProvider.GetUtcNow();
        GpuMemoryReading gpu = _gpuMemory.Read();
        SystemMemoryReading memory = _systemMemory.Read();
        SystemStats stats = await _comfyUi.GetSystemStatsAsync(ct).ConfigureAwait(false);

        // A row has one column for ComfyUI's free VRAM. With any other number of devices there is no single value to
        // put there, and picking one would be a guess.
        if (stats.Devices.Count != 1)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"ComfyUI reported {stats.Devices.Count} devices. Exactly one is required."));
        }

        MeasurementRow row = new(
            RunId: runId,
            Iteration: Iteration,
            StepName: stepName,
            TimestampUtc: timestampUtc,
            DedicatedVramBytes: gpu.DedicatedBytes,
            SharedVramBytes: gpu.SharedBytes,
            SystemRamBytes: memory.UsedBytes,
            ComfyUiFreeVramBytes: stats.Devices[0].VramFreeBytes,
            Elapsed: elapsed,
            Notes: string.Empty);

        return new Sample(row, stats);
    }

    // Runs one generation and samples after it. The elapsed time runs from just before the submit to just after the
    // wait returns, so it is the time a caller waits for one image. The sample is not part of it.
    private async Task<MeasurementRow> GenerateAsync(
        string runId, string stepName, string graph, RoundTripOptions options, CancellationToken ct)
    {
        long start = _timeProvider.GetTimestamp();
        string promptId = await _comfyUi.SubmitPromptAsync(graph, ct).ConfigureAwait(false);
        await _comfyUi.WaitForCompletionAsync(promptId, options.PollInterval, options.GenerationTimeout, ct).ConfigureAwait(false);
        TimeSpan elapsed = _timeProvider.GetElapsedTime(start);

        Sample sample = await SampleAsync(runId, stepName, elapsed, ct).ConfigureAwait(false);
        return sample.Row;
    }

    // The capacity check. It goes through the same mapper and evaluator as the final verdict, so "over the limit" means
    // the same here as there, including that a reading equal to the limit passes. Only the after-free rule counts:
    // the rows of the later steps do not exist yet, and their rules report "not measured" at this point.
    private static bool DedicatedAfterFreeIsOverLimit(List<MeasurementRow> rows, HarnessThresholds thresholds)
    {
        IReadOnlyList<ThresholdViolation> violations =
            ThresholdEvaluator.Evaluate(RoundTripReadingsMapper.Map(rows), thresholds);
        return violations.Any(violation => violation.Rule == ThresholdRule.DedicatedAfterFree);
    }

    // One sample: the row, and the stats it came from. The first sample's stats also give the versions for the stack.
    private readonly record struct Sample(MeasurementRow Row, SystemStats Stats);
}
