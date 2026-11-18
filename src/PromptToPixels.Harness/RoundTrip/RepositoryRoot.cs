namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Finds the repository root: the nearest folder, from a start folder upward, that holds the solution file.
/// </summary>
/// <remarks>
/// The disk is reached only through the <c>fileExists</c> function the caller passes (normally
/// <see cref="File.Exists(string)"/>). That keeps the search testable on plain path strings, with no files, on any
/// operating system.
/// </remarks>
public static class RepositoryRoot
{
    /// <summary>The file that marks the repository root.</summary>
    public const string SolutionFileName = "PromptToPixels.slnx";

    /// <summary>
    /// Walks from <paramref name="startDirectory"/> up through its parents and returns the first folder for which
    /// <paramref name="fileExists"/> is true for that folder joined with <see cref="SolutionFileName"/>.
    /// </summary>
    /// <remarks>
    /// A trailing separator on <paramref name="startDirectory"/> is accepted, and the result has none, except when the
    /// marker is in a filesystem root: then the root is returned as written, such as "/" or "C:\".
    /// </remarks>
    /// <param name="startDirectory">The folder to start in, such as <see cref="AppContext.BaseDirectory"/>.</param>
    /// <param name="fileExists">Tells whether a file exists at a path. It is the only way this method reaches the disk.</param>
    /// <returns>The nearest folder that holds the solution file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="startDirectory"/> or <paramref name="fileExists"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="startDirectory"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">No folder from the start folder upward holds the solution file.</exception>
    public static string Find(string startDirectory, Func<string, bool> fileExists)
    {
        ArgumentException.ThrowIfNullOrEmpty(startDirectory);
        ArgumentNullException.ThrowIfNull(fileExists);

        // Trimmed first, so the folder that is returned carries no trailing separator of its own.
        string? current = Path.TrimEndingDirectorySeparator(startDirectory);
        while (!string.IsNullOrEmpty(current))
        {
            if (fileExists(Path.Combine(current, SolutionFileName)))
            {
                return current;
            }

            // The loop ends when no parent is left (null or empty).
            current = Path.GetDirectoryName(current);
        }

        // No path in the message: it would show where the code ran, which is not needed to understand the failure.
        throw new InvalidOperationException($"{SolutionFileName} was not found in the start folder or any folder above it.");
    }
}
