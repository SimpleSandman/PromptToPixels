using PromptToPixels.Data.Scaffolding;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Compares two sets of generated files by name and by text, and reports the differences as lines that hold only file
/// names and line numbers.
/// </summary>
/// <remarks>
/// <para>
/// The texts are compared after <see cref="Normalize"/>, so a checkout whose line endings differ from the scaffolder's, or
/// an editor that added a byte order mark, is not a difference. Everything else is: a trailing space, a missing final
/// line ending, or a byte order mark inside the text.
/// </para>
/// <para>
/// No line ever holds file text or a path, so a failure message built from the lines can go into a test log.
/// </para>
/// </remarks>
public static class GeneratedModelComparison
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>
    /// Removes one byte order mark at the very start, then turns every carriage return and line feed pair into a line
    /// feed, then every carriage return that is left into a line feed. Nothing else is changed.
    /// </summary>
    /// <param name="text">The text to normalize.</param>
    /// <returns>The normalized text.</returns>
    public static string Normalize(string text)
    {
        string withoutMark = text.Length > 0 && text[0] == ByteOrderMark ? text[1..] : text;
        return withoutMark
            .Replace(new string([CarriageReturn, LineFeed]), new string(LineFeed, 1), StringComparison.Ordinal)
            .Replace(CarriageReturn, LineFeed);
    }

    /// <summary>Compares the expected files with the actual ones and returns one line for each difference.</summary>
    /// <param name="expected">The files that should be there, each name once.</param>
    /// <param name="actual">The files that are there, each name once.</param>
    /// <returns>
    /// The lines, sorted by file name with an ordinal comparison, and empty when the two are equal: <c>Missing: name</c>
    /// for a name only in <paramref name="expected"/>, <c>Extra: name</c> for a name only in <paramref name="actual"/>, and
    /// <c>Changed: name, first difference at line n</c> for a name in both whose normalized texts differ.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="expected"/> or <paramref name="actual"/> is null.</exception>
    public static IReadOnlyList<string> Compare(IReadOnlyList<GeneratedFile> expected, IReadOnlyList<GeneratedFile> actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        Dictionary<string, string> expectedTexts = expected.ToDictionary(file => file.Name, file => file.Text, StringComparer.Ordinal);
        Dictionary<string, string> actualTexts = actual.ToDictionary(file => file.Name, file => file.Text, StringComparer.Ordinal);

        List<string> differences = [];
        foreach (string name in expectedTexts.Keys.Union(actualTexts.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!actualTexts.TryGetValue(name, out string? actualText))
            {
                differences.Add("Missing: " + name);
            }
            else if (!expectedTexts.TryGetValue(name, out string? expectedText))
            {
                differences.Add("Extra: " + name);
            }
            else if (FirstDifferentLine(Normalize(expectedText), Normalize(actualText)) is int line)
            {
                differences.Add("Changed: " + name + ", first difference at line " + line);
            }
        }

        return differences;
    }

    // The number, counted from 1, of the first line that differs or that only one text has, or null when the texts are
    // equal. Both texts are split at line feeds.
    private static int? FirstDifferentLine(string expected, string actual)
    {
        string[] expectedLines = expected.Split(LineFeed);
        string[] actualLines = actual.Split(LineFeed);
        int count = Math.Max(expectedLines.Length, actualLines.Length);
        for (int i = 0; i < count; i++)
        {
            if (i >= expectedLines.Length
                || i >= actualLines.Length
                || !string.Equals(expectedLines[i], actualLines[i], StringComparison.Ordinal))
            {
                return i + 1;
            }
        }

        return null;
    }
}
