using PromptToPixels.Harness.RoundTrip;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RoundTripSteps: the seven step names, their exact text, and their run order.
/// </summary>
/// <remarks>
/// Interview angle: names as a contract. The step names end up in CSV files and are matched ordinally by the mapper, so
/// a renamed constant would silently stop a reading from being mapped. One test pins the literal text, so a rename fails
/// here, and the other pins that the list is built from the constants, so the two can't drift apart.
/// </remarks>
public class RoundTripStepsTests
{
    // Proves the run order and the exact text of every name, written as literals so a changed constant can't pass by
    // checking itself.
    [Fact]
    public void InRunOrder_IsTheSevenNamesInOrder()
    {
        Assert.Equal(
            ["start", "baseline", "generate_cold", "generate_warm", "after_free", "llm_loaded", "llm_ejected"],
            RoundTripSteps.InRunOrder);
    }

    // Proves the list holds the constants themselves, in run order, so code that uses a constant and code that walks the
    // list agree.
    [Fact]
    public void InRunOrder_IsBuiltFromTheConstants()
    {
        Assert.Equal(
            [
                RoundTripSteps.Start,
                RoundTripSteps.Baseline,
                RoundTripSteps.GenerateCold,
                RoundTripSteps.GenerateWarm,
                RoundTripSteps.AfterFree,
                RoundTripSteps.LlmLoaded,
                RoundTripSteps.LlmEjected,
            ],
            RoundTripSteps.InRunOrder);
    }
}
