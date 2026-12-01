namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// The variable references in a Compose file's text, split into those written with braces and those without.
/// </summary>
/// <remarks>
/// <para>
/// This is a test helper, so that the tests can check that every variable <c>compose.yaml</c> uses has a line in
/// <c>.env.example</c>, and the other way round. It reads only the reference forms that Compose documents: <c>$$</c> is
/// a literal dollar sign, <c>${NAME...}</c> is a reference with braces, and <c>$NAME</c> one without. It does not
/// interpret what follows a name, such as <c>:?message</c> or <c>:-default</c>, so a reference nested inside a default
/// value is found too.
/// </para>
/// <para>
/// It is written with plain string and character operations and no regular expression. Every read of a character checks
/// first that the position is inside the text.
/// </para>
/// </remarks>
public sealed class ComposeVariables
{
    // Only Find makes an instance.
    private ComposeVariables(IReadOnlyList<string> braced, IReadOnlyList<string> unbraced)
    {
        Braced = braced;
        Unbraced = unbraced;
    }

    /// <summary>The names referenced as <c>${NAME</c>, each once, in the order of first appearance.</summary>
    public IReadOnlyList<string> Braced { get; }

    /// <summary>The names referenced as <c>$NAME</c>, each once, in the order of first appearance.</summary>
    public IReadOnlyList<string> Unbraced { get; }

    /// <summary>Finds the variable references in a text.</summary>
    /// <param name="text">The text to read, such as the code lines of a Compose file joined with line feeds.</param>
    /// <returns>
    /// The names found. A variable name starts with an ASCII letter or an underscore and goes on with ASCII letters,
    /// digits, and underscores. A closing brace is not required.
    /// </returns>
    public static ComposeVariables Find(string text)
    {
        List<string> braced = [];
        List<string> unbraced = [];
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] != '$')
            {
                i++;
                continue;
            }

            // Two dollar signs are a literal dollar sign, so neither starts a reference.
            if (i + 1 < text.Length && text[i + 1] == '$')
            {
                i += 2;
                continue;
            }

            // A brace and then a name. Reading goes on directly after the name, so a reference inside a default value is
            // found too.
            if (i + 1 < text.Length && text[i + 1] == '{')
            {
                int bracedEnd = NameEnd(text, i + 2);
                if (bracedEnd > i + 2)
                {
                    AddOnce(braced, text[(i + 2)..bracedEnd]);
                    i = bracedEnd;
                    continue;
                }
            }
            else
            {
                int unbracedEnd = NameEnd(text, i + 1);
                if (unbracedEnd > i + 1)
                {
                    AddOnce(unbraced, text[(i + 1)..unbracedEnd]);
                    i = unbracedEnd;
                    continue;
                }
            }

            // Any other dollar sign starts no reference and is skipped by itself.
            i++;
        }

        return new ComposeVariables(braced.AsReadOnly(), unbraced.AsReadOnly());
    }

    // Returns the position just after the variable name that starts at the given position, or that position itself when
    // no name starts there. The position may be past the end of the text, and then no name starts there.
    private static int NameEnd(string text, int start)
    {
        if (start >= text.Length || !IsNameStart(text[start]))
        {
            return start;
        }

        int end = start + 1;
        while (end < text.Length && (IsNameStart(text[end]) || text[end] is >= '0' and <= '9'))
        {
            end++;
        }

        return end;
    }

    // True for an ASCII letter or an underscore. Letters outside ASCII are not part of a name.
    private static bool IsNameStart(char c)
    {
        return c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';
    }

    // Adds the name unless the list already holds it. List<string>.Contains compares strings ordinally.
    private static void AddOnce(List<string> names, string name)
    {
        if (!names.Contains(name))
        {
            names.Add(name);
        }
    }
}
