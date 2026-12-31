namespace PromptToPixels.Solution.Tests;

/// <summary>
/// The two line rules that the guards of this project share: which line is a comment line, and how the lines of a text
/// are counted.
/// </summary>
/// <remarks>
/// Both work on text only and never read a file, so sample lines can test them. The rule for a comment is about the start
/// of a line: a line of code with a comment at its end is a line of code. It knows no block comment.
/// </remarks>
public static class SourceText
{
    // Special characters, built from their numbers so that no escape sequence is typed into this file.
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;

    /// <summary>Tells whether a line is a comment line.</summary>
    /// <param name="line">One line of a source text.</param>
    /// <returns>
    /// True exactly when the first characters after any spaces and tabs are two slashes. A documentation comment starts
    /// with them too. An empty line is not a comment line.
    /// </returns>
    public static bool IsCommentLine(string line)
    {
        return line.TrimStart(' ', Tab).StartsWith("//", StringComparison.Ordinal);
    }

    /// <summary>Returns the numbers of the lines that a rule accepts.</summary>
    /// <param name="text">
    /// The text, cut into lines at every line feed. A carriage return before a line feed stays at the end of its line.
    /// </param>
    /// <param name="accepts">The rule, called once for each line.</param>
    /// <returns>
    /// The numbers of the accepted lines, in the order of the text. The first line is line 1, and every line counts, an
    /// empty one too.
    /// </returns>
    public static IReadOnlyList<int> LineNumbers(string text, Func<string, bool> accepts)
    {
        string[] lines = text.Split(LineFeed);
        List<int> numbers = [];
        for (int i = 0; i < lines.Length; i++)
        {
            if (accepts(lines[i]))
            {
                numbers.Add(i + 1);
            }
        }

        return numbers.AsReadOnly();
    }
}
