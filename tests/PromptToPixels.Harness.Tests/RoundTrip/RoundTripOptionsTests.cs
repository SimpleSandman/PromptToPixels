using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.RoundTrip;
using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests the defaults of RoundTripOptions: the limits and the three time values a run uses when the caller sets only
/// the two required values.
/// </summary>
/// <remarks>
/// Interview angle: defaults are behavior. A run that sets nothing but the workflow and the stack polls, times out, and
/// settles with these numbers, so a changed default changes every such run without any call site changing. The three
/// expected times are written as literals, not read from the record, so a wrong default can't pass by checking itself.
/// </remarks>
public class RoundTripOptionsTests
{
    // Proves the four defaults: the default limits, a 250 ms poll interval, a 120 s generation timeout, and a 2 s settle
    // delay.
    [Fact]
    public void Defaults_MatchTheSpec()
    {
        RoundTripOptions options = new()
        {
            WorkflowJson = "{}",
            Stack = new RunMetadata(
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                RunMetadata.NotRecorded,
                8192),
        };

        Assert.Same(HarnessThresholds.Default, options.Thresholds);
        Assert.Equal(TimeSpan.FromMilliseconds(250), options.PollInterval);
        Assert.Equal(TimeSpan.FromSeconds(120), options.GenerationTimeout);
        Assert.Equal(TimeSpan.FromSeconds(2), options.SettleDelay);
    }
}
