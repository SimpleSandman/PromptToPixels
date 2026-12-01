namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>
/// Reads the repository files that the test project copies to its output folder, and picks the code lines of a text.
/// </summary>
/// <remarks>
/// The project file copies <c>compose.yaml</c> and <c>.env.example</c> from the repository root to the folder
/// <c>RepoFiles</c> under the output folder, so the tests read them there without searching for the repository.
/// </remarks>
public static class RepoFileText
{
    // The line feed, built from its number so that no escape sequence is typed into this file.
    private const char LineFeed = (char)10;

    /// <summary>Returns the text of a file copied to <c>RepoFiles</c> under the output folder.</summary>
    /// <param name="fileName">The file name, such as <c>compose.yaml</c>.</param>
    /// <returns>The whole text of the file.</returns>
    public static string Read(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "RepoFiles", fileName));
    }

    /// <summary>Returns the code lines of a text: every line, trimmed, except empty lines and comment lines.</summary>
    /// <param name="text">The text, cut into lines at every line feed.</param>
    /// <returns>
    /// The lines, each trimmed, in the order of the text, leaving out lines that are empty after trimming and lines whose
    /// first character after trimming is <c>#</c>. Trimming also removes a carriage return at the end of a line.
    /// </returns>
    public static IReadOnlyList<string> CodeLines(string text)
    {
        List<string> lines = [];
        foreach (string rawLine in text.Split(LineFeed))
        {
            string line = rawLine.Trim();
            if (line.Length > 0 && line[0] != '#')
            {
                lines.Add(line);
            }
        }

        return lines.AsReadOnly();
    }
}
