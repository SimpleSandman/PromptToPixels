namespace PromptToPixels.Solution.Tests.Words;

/// <summary>
/// Finds the lines of a README that hold one of four pattern terms, and tells which files of the repository are READMEs.
/// </summary>
/// <remarks>
/// <para>
/// The last rule of the project-readme skill puts the four terms off limits, because the code has none of the four today.
/// A README that used one would claim something that no reader could find in the code. The list here and the list in the
/// skill change together, and only when the code changes first.
/// </para>
/// <para>
/// The check reads a text and never a file, and it works line by line, so it does not see a term that a line end cuts in
/// two. It returns line numbers only, never the text of a line.
/// </para>
/// </remarks>
public static class PatternWordCheck
{
    /// <summary>The four terms, in lower case. They are found without regard to letter case.</summary>
    public static IReadOnlyList<string> Terms { get; } =
    [
        "domain event",
        "domain service",
        "bounded context",
        "ubiquitous language",
    ];

    /// <summary>Returns the numbers of the lines that hold a term.</summary>
    /// <param name="text">The text of a README, cut into lines at every line feed.</param>
    /// <returns>
    /// The numbers of the lines in the order of the text, counted from 1. Every line is looked at, because a README has no
    /// comment lines. A longer word that starts with a term's last word counts too, such as its plural.
    /// </returns>
    public static IReadOnlyList<int> HitLines(string text)
    {
        return SourceText.LineNumbers(
            text,
            line => Terms.Any(term => line.Contains(term, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Tells whether a file is a README that the scan reads.</summary>
    /// <param name="relativePath">The file's path from the repository root, written with forward slashes.</param>
    /// <returns>
    /// True exactly when the file's name is <c>README.md</c> in any letter case and no folder part of the path is
    /// <c>bin</c>, <c>obj</c>, or <c>.git</c>, compared ordinally.
    /// </returns>
    public static bool IsReadme(string relativePath)
    {
        // The last part is the file name, and the parts before it are the folders.
        string[] parts = relativePath.Split('/');
        return string.Equals(parts[^1], "README.md", StringComparison.OrdinalIgnoreCase)
            && !parts[..^1].Any(IsSkippedFolder);
    }

    // True for the two folders of build output and for the folder of git's own files.
    private static bool IsSkippedFolder(string folder)
    {
        return string.Equals(folder, "bin", StringComparison.Ordinal)
            || string.Equals(folder, "obj", StringComparison.Ordinal)
            || string.Equals(folder, ".git", StringComparison.Ordinal);
    }
}
