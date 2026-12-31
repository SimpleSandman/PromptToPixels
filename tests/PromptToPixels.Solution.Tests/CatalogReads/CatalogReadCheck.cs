namespace PromptToPixels.Solution.Tests.CatalogReads;

/// <summary>
/// Finds the lines of a source text that name the server's catalog of databases, and among them the lines that do not ask
/// for one database by name. Also tells which files the scan of the test sources reads.
/// </summary>
/// <remarks>
/// <para>
/// A read of the whole catalog of databases also sees the scratch databases that other test classes create and drop at
/// the same time. A test that compares two such reads can therefore fail although nothing is wrong. A read with
/// <see cref="NameFilter"/> asks for one database only, so it sees nothing of another class.
/// </para>
/// <para>
/// The helper reads a text and never a file, and it works line by line: a line names the catalog when it holds
/// <see cref="CatalogName"/> in any letter case, and the read on it asks for one name when the same line holds
/// <see cref="NameFilter"/> exactly. It does not see a query that is built from pieces at run time. It returns line
/// numbers only, never the text of a line.
/// </para>
/// <para>
/// The catalog's name is built from two parts, so that this file does not itself hold a catalog read.
/// </para>
/// </remarks>
public static class CatalogReadCheck
{
    /// <summary>The name of the server's catalog of databases, built from two parts.</summary>
    public const string CatalogName = "pg_" + "database";

    /// <summary>The filter that makes a catalog read ask for one database by name. Only this exact text counts.</summary>
    public const string NameFilter = "WHERE datname = @name";

    // The line feed, built from its number so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;

    /// <summary>Returns the numbers of the lines that name the catalog of databases.</summary>
    /// <param name="text">The source text, cut into lines at every line feed.</param>
    /// <returns>
    /// The numbers of the lines that hold <see cref="CatalogName"/>, found without regard to letter case, in the order of
    /// the text. The first line is line 1, and every line counts, an empty one too.
    /// </returns>
    public static IReadOnlyList<int> NamingLines(string text)
    {
        return NumbersOfLines(text, NamesCatalog);
    }

    /// <summary>Returns the numbers of the lines that name the catalog of databases without the filter by name.</summary>
    /// <param name="text">The source text, cut into lines at every line feed.</param>
    /// <returns>
    /// The numbers of the lines that hold <see cref="CatalogName"/>, found without regard to letter case, and do not hold
    /// <see cref="NameFilter"/>, compared ordinally, in the order of the text. The rule is per line: a filter on another
    /// line does not count. The first line is line 1, and every line counts, an empty one too.
    /// </returns>
    public static IReadOnlyList<int> UnfilteredLines(string text)
    {
        return NumbersOfLines(text, line => NamesCatalog(line) && !line.Contains(NameFilter, StringComparison.Ordinal));
    }

    /// <summary>Tells whether the scan of the test sources reads a file.</summary>
    /// <param name="relativePath">The file's path relative to the repository root, written with forward slashes.</param>
    /// <returns>
    /// True exactly when the path ends with <c>.cs</c>, compared ordinally, and no folder part of it is <c>bin</c> or
    /// <c>obj</c>, compared ordinally. The folder parts are the parts between the slashes without the last part, which is
    /// the file name. So build output is left out, and a file named <c>bin.cs</c> or a folder such as <c>Cabinet</c> is not.
    /// </returns>
    public static bool IsScanned(string relativePath)
    {
        if (!relativePath.EndsWith(".cs", StringComparison.Ordinal))
        {
            return false;
        }

        // The last part is the file name, so it is not compared with the folder names.
        string[] parts = relativePath.Split('/');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (string.Equals(parts[i], "bin", StringComparison.Ordinal)
                || string.Equals(parts[i], "obj", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // True when the line holds the catalog's name, in any letter case.
    private static bool NamesCatalog(string line)
    {
        return line.Contains(CatalogName, StringComparison.OrdinalIgnoreCase);
    }

    // Cuts the text at every line feed and returns the numbers, counted from 1, of the lines the test accepts. A carriage
    // return before a line feed stays at the end of its line, where it cannot split the name or the filter.
    private static IReadOnlyList<int> NumbersOfLines(string text, Func<string, bool> accepts)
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
