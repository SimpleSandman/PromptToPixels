using System.Globalization;
using System.Text.RegularExpressions;

using PromptToPixels.Integrations.Processes;

namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// Thrown when an <c>lms</c> command timed out, exited with a non-zero code, or exited with code 0 but left LM Studio
/// in a state the controller did not expect.
/// </summary>
/// <remarks>
/// The message has five lines, joined with "\n" so it is the same on every OS:
/// <code>
/// {reason}
/// Arguments: {arguments joined with single spaces}
/// Exit code: {n}            (or "The command timed out." when the result timed out)
/// Standard output: {text}
/// Standard error: {text}
/// </code>
/// Each output text has ANSI escape sequences removed, is trimmed, and is then cut to its first 300 characters, so a
/// log line stays readable and the reason is not buried under output. Text that ends up empty shows as "(empty)".
/// <see cref="Result"/> keeps the full, unchanged output.
/// </remarks>
public sealed partial class LmStudioCommandException : Exception
{
    // How many characters of each output text the message shows, counted after escape sequences are removed.
    private const int MaxOutputLength = 300;

    /// <summary>Creates the exception for one command run.</summary>
    /// <param name="reason">A short sentence that says what went wrong. It is the first line of the message.</param>
    /// <param name="arguments">The arguments the command was run with.</param>
    /// <param name="result">How the command ended.</param>
    public LmStudioCommandException(string reason, IReadOnlyList<string> arguments, ProcessResult result)
        : base(BuildMessage(reason, arguments, result))
    {
        Arguments = arguments;
        Result = result;
    }

    /// <summary>The arguments the command was run with.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>How the command ended, with its full output.</summary>
    public ProcessResult Result { get; }

    // An ANSI escape sequence as terminals use them for color, cursor movement, and erasing: the ESC character, "[", any
    // digits, semicolons, or question marks, then one letter. [0-9] rather than \d, so other scripts' digits don't count.
    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex AnsiEscapeSequence();

    // The five-line message described in the class remarks. The exit code is formatted with the invariant culture so
    // the message is the same on every machine.
    private static string BuildMessage(string reason, IReadOnlyList<string> arguments, ProcessResult result)
    {
        string exit = result.TimedOut
            ? "The command timed out."
            : "Exit code: " + (result.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "none");

        return string.Join(
            "\n",
            reason,
            "Arguments: " + string.Join(" ", arguments),
            exit,
            "Standard output: " + CleanOutput(result.StandardOutput),
            "Standard error: " + CleanOutput(result.StandardError));
    }

    // Removes escape sequences first and cuts second, so a sequence never counts toward the 300 characters and a cut can
    // never leave half a sequence behind. Trimming drops the trailing newline most output ends with.
    private static string CleanOutput(string output)
    {
        string text = AnsiEscapeSequence().Replace(output, "").Trim();
        if (text.Length > MaxOutputLength)
        {
            text = text[..MaxOutputLength];
        }

        return text.Length == 0 ? "(empty)" : text;
    }
}
