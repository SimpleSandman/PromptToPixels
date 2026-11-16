using PromptToPixels.Integrations.LmStudio;
using PromptToPixels.Integrations.Processes;

using Xunit;

namespace PromptToPixels.Integrations.Tests.LmStudio;

/// <summary>
/// Tests the message LmStudioCommandException builds: the reason, the arguments, the exit code or the timeout, and
/// both output texts, cleaned of terminal escape sequences and cut to 300 characters.
/// </summary>
/// <remarks>
/// Interview angle: designing an error message for the person reading the log. A failed CLI call is only useful in a
/// log if it says what ran, how it ended, and what the tool said, without a wall of terminal color codes or progress
/// output. Each test compares the whole message, so the format is pinned exactly, and the original output stays
/// available, unchanged, on the Result property.
/// </remarks>
public class LmStudioCommandExceptionTests
{
    // The arguments of a load with the captured model key and settings, so every argument kind shows up in a message.
    private static readonly string[] LoadArguments = ["load", "qwen/qwen3.5-9b", "--gpu", "max", "--context-length", "8192"];

    // A finished, unsuccessful run with the given output texts. The duration is not part of the message.
    private static ProcessResult Exited(int exitCode, string standardOutput, string standardError)
    {
        return new ProcessResult(exitCode, standardOutput, standardError, TimedOut: false, Duration: TimeSpan.FromSeconds(1));
    }

    // Proves the message holds the reason, every argument in order, the exit code, and both output texts, in the
    // five-line format, and that each output's trailing newline is trimmed. It also proves the exception keeps the
    // arguments and the very same result object, so code can read the full output that the message shortens.
    [Fact]
    public void Message_ContainsReasonArgumentsExitCodeAndOutputs()
    {
        ProcessResult result = Exited(1, "stdout text\n", "stderr text\n");

        LmStudioCommandException ex = new("Loading the model failed.", LoadArguments, result);

        Assert.Equal(
            "Loading the model failed.\n"
            + "Arguments: load qwen/qwen3.5-9b --gpu max --context-length 8192\n"
            + "Exit code: 1\n"
            + "Standard output: stdout text\n"
            + "Standard error: stderr text",
            ex.Message);
        Assert.Equal(LoadArguments, ex.Arguments);
        Assert.Same(result, ex.Result);
    }

    // Proves ANSI escape sequences are removed from the output: a color sequence (with a semicolon), a cursor movement
    // followed by a hide-cursor sequence (with a question mark), and an erase-line sequence. Only the visible text is
    // left. The empty standard error shows as "(empty)".
    [Theory]
    [InlineData("\u001b[32;1mModel loaded\u001b[0m", "Model loaded")]
    [InlineData("\u001b[1A\u001b[?25lLoading", "Loading")]
    [InlineData("\u001b[2KDone", "Done")]
    public void Message_AnsiSequences_AreRemoved(string standardOutput, string expectedText)
    {
        LmStudioCommandException ex = new("Loading the model failed.", ["load"], Exited(1, standardOutput, ""));

        Assert.Equal(
            "Loading the model failed.\n"
            + "Arguments: load\n"
            + "Exit code: 1\n"
            + "Standard output: " + expectedText + "\n"
            + "Standard error: (empty)",
            ex.Message);
    }

    // Proves each output text longer than 300 characters is cut to exactly its first 300. Standard output starts with a
    // 5-character color sequence before 310 letters: removing the sequence first leaves 300 letters, while cutting first
    // would leave only 295. So the test also proves sequences are removed before the cut.
    [Fact]
    public void Message_LongOutput_IsCutTo300Characters()
    {
        string standardOutput = "\u001b[31m" + new string('a', 310);
        string standardError = new string('b', 301);

        LmStudioCommandException ex = new("Listing the loaded models failed.", ["ps", "--json"], Exited(1, standardOutput, standardError));

        Assert.Equal(
            "Listing the loaded models failed.\n"
            + "Arguments: ps --json\n"
            + "Exit code: 1\n"
            + "Standard output: " + new string('a', 300) + "\n"
            + "Standard error: " + new string('b', 300),
            ex.Message);
    }

    // Proves a timed-out result says "timed out" and shows no exit code: a killed process has none, and printing a
    // made-up one would mislead. The standard output is the captured text from a load with an unknown model key.
    [Fact]
    public void Message_TimedOut_SaysTimedOutWithoutExitCode()
    {
        ProcessResult result = new(null, "Cannot find a model matching the provided model key", "", TimedOut: true, Duration: TimeSpan.FromSeconds(60));

        LmStudioCommandException ex = new("Loading the model failed.", LoadArguments, result);

        Assert.Equal(
            "Loading the model failed.\n"
            + "Arguments: load qwen/qwen3.5-9b --gpu max --context-length 8192\n"
            + "The command timed out.\n"
            + "Standard output: Cannot find a model matching the provided model key\n"
            + "Standard error: (empty)",
            ex.Message);
        Assert.DoesNotContain("Exit code", ex.Message);
    }

    // Proves a result with no exit code that did not time out (only a broken runner could return one) still gives a
    // readable message, with "Exit code: none", instead of an empty number or a misleading "timed out".
    [Fact]
    public void Message_NoExitCodeWithoutTimeout_SaysExitCodeNone()
    {
        ProcessResult result = new(null, "", "", TimedOut: false, Duration: TimeSpan.FromSeconds(1));

        LmStudioCommandException ex = new("Listing the loaded models failed.", ["ps", "--json"], result);

        Assert.Equal(
            "Listing the loaded models failed.\n"
            + "Arguments: ps --json\n"
            + "Exit code: none\n"
            + "Standard output: (empty)\n"
            + "Standard error: (empty)",
            ex.Message);
    }
}
