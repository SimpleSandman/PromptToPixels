using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// Picks the limits for a benchmark run: the defaults, or the defaults with a warm-generation limit of zero for a run
/// that has to fail.
/// </summary>
/// <remarks>
/// A forced failure is there to show, end to end, that an exceeded limit fails the test and the command that ran it.
/// A limit of zero needs no knowledge of the machine for that: any warm generation time of one tick or more is over
/// it. The other five limits stay as they are, so the forced run differs from a normal one in exactly one number.
/// </remarks>
public static class BenchmarkThresholds
{
    /// <summary>Returns the limits for a run.</summary>
    /// <param name="forcedFailure">True for a run that must fail on purpose.</param>
    /// <returns>
    /// <see cref="HarnessThresholds.Default"/>, or a copy of it with <see cref="HarnessThresholds.MaxWarmGenerationTime"/>
    /// set to zero when <paramref name="forcedFailure"/> is true.
    /// </returns>
    public static HarnessThresholds From(bool forcedFailure)
    {
        return forcedFailure
            ? HarnessThresholds.Default with { MaxWarmGenerationTime = TimeSpan.Zero }
            : HarnessThresholds.Default;
    }
}
