namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// The lines of an env template such as <c>.env.example</c>: the well-formed <c>NAME=value</c> entries, and every other
/// line that is not a comment or blank.
/// </summary>
/// <remarks>
/// <para>
/// This is a test helper, so that the tests can check the committed template: every value empty, no line that Docker
/// Compose would read in an unexpected way, and no name twice. It follows the line rules Compose documents for its
/// <c>.env</c> file: a line starting with <c>#</c> is a comment, blank lines are ignored, a line is <c>VAR=VAL</c>, and
/// spaces around the value are ignored.
/// </para>
/// <para>
/// It is written with plain string and character operations and no regular expression.
/// </para>
/// </remarks>
public sealed class EnvTemplate
{
    // Line break characters, built from their numbers so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;

    // Only Parse makes an instance.
    private EnvTemplate(IReadOnlyList<EnvEntry> entries, IReadOnlyList<string> malformedLines)
    {
        Entries = entries;
        MalformedLines = malformedLines;
    }

    /// <summary>The entries, in the order of the text. A name that appears twice gives two entries.</summary>
    public IReadOnlyList<EnvEntry> Entries { get; }

    /// <summary>
    /// Each line that is not skipped and is not an entry, trimmed, in the order of the text: a line with no equals sign,
    /// or one whose part before the first equals sign is not a variable name.
    /// </summary>
    public IReadOnlyList<string> MalformedLines { get; }

    /// <summary>Reads an env template.</summary>
    /// <param name="text">
    /// The text. It is cut into lines at every line feed, and a carriage return at the end of a line is removed.
    /// </param>
    /// <returns>
    /// The entries and the malformed lines. A line that is empty, only white space, or has <c>#</c> as its first
    /// character after leading white space is skipped. For any other line, the part before the first <c>=</c>, trimmed,
    /// is the name, and the part after it, trimmed, is the value. A variable name starts with an ASCII letter or an
    /// underscore and goes on with ASCII letters, digits, and underscores.
    /// </returns>
    public static EnvTemplate Parse(string text)
    {
        List<EnvEntry> entries = [];
        List<string> malformed = [];
        foreach (string rawLine in text.Split(LineFeed))
        {
            string line = rawLine.EndsWith(CarriageReturn) ? rawLine[..^1] : rawLine;
            string start = line.TrimStart();
            if (start.Length == 0 || start[0] == '#')
            {
                continue;
            }

            // Only the first equals sign separates the name from the value, so a value may hold more of them.
            int equals = line.IndexOf('=');
            if (equals >= 0)
            {
                string name = line[..equals].Trim();
                if (IsVariableName(name))
                {
                    entries.Add(new EnvEntry(name, line[(equals + 1)..].Trim()));
                    continue;
                }
            }

            malformed.Add(line.Trim());
        }

        return new EnvTemplate(entries.AsReadOnly(), malformed.AsReadOnly());
    }

    // True when the text is a variable name: an ASCII letter or an underscore, then ASCII letters, digits, and
    // underscores. An empty text is not a name.
    private static bool IsVariableName(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool letterOrUnderscore = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';
            bool digit = c is >= '0' and <= '9';
            if (!letterOrUnderscore && !(digit && i > 0))
            {
                return false;
            }
        }

        return true;
    }
}
