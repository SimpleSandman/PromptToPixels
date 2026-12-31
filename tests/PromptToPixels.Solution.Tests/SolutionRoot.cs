namespace PromptToPixels.Solution.Tests;

/// <summary>
/// Finds the repository root: the nearest folder, from a start folder upward, that holds the solution file.
/// </summary>
/// <remarks>
/// <para>
/// The disk is reached only through the <c>fileExists</c> function the caller passes (normally
/// <see cref="File.Exists(string)"/>), so the search can be tested on plain path strings with no files.
/// </para>
/// <para>
/// PromptToPixels.Data and PromptToPixels.Harness each have the same search, in <c>RepositoryLocator.FindRoot</c> and in
/// <c>RepositoryRoot.Find</c>. This project references neither, so that it has no tie to any one project, and has its
/// own. Two things differ. This search checks no argument, because only the tests of this project call it. It also does
/// not trim a separator at the end of the start folder: such a start folder is looked at twice, once with the separator
/// and once without, which changes no result here.
/// </para>
/// </remarks>
public static class SolutionRoot
{
    /// <summary>The file that marks the repository root.</summary>
    public const string MarkerFileName = "PromptToPixels.slnx";

    /// <summary>
    /// Walks from <paramref name="startDirectory"/> up through its parents and returns the first folder for which
    /// <paramref name="fileExists"/> is true for that folder joined with <see cref="MarkerFileName"/>.
    /// </summary>
    /// <param name="startDirectory">The folder to start in, such as <see cref="AppContext.BaseDirectory"/>.</param>
    /// <param name="fileExists">Tells whether a file exists at a path. It is the only way this method reaches the disk.</param>
    /// <returns>The nearest folder that holds the solution file, or null when no folder from the start upward does.</returns>
    public static string? Find(string startDirectory, Func<string, bool> fileExists)
    {
        string? current = startDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            if (fileExists(Path.Combine(current, MarkerFileName)))
            {
                return current;
            }

            // The loop ends when no parent is left (null or empty).
            current = Path.GetDirectoryName(current);
        }

        return null;
    }
}
