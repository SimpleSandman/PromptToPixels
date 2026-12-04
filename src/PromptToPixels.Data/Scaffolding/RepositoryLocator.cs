namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// Finds the repository root, the nearest folder from a start folder upward that holds the solution file, and names the
/// two paths under it that the <c>scaffold</c> command needs.
/// </summary>
/// <remarks>
/// <para>
/// The disk is reached only through the <c>fileExists</c> function the caller passes (normally
/// <see cref="File.Exists(string)"/>), so the search can be tested on plain path strings with no files.
/// </para>
/// <para>
/// PromptToPixels.Harness has the same search in <c>RepositoryRoot.Find</c>. Data does not reference Harness, so it has
/// its own. The one difference: this search returns null when no folder qualifies, so the command can write a line of
/// its own instead of catching an exception.
/// </para>
/// </remarks>
public static class RepositoryLocator
{
    /// <summary>The file that marks the repository root.</summary>
    public const string SolutionFileName = "PromptToPixels.slnx";

    /// <summary>
    /// The Data project file, relative to the root, with forward slashes. Joined to the root with
    /// <see cref="Path.Combine(string, string)"/>.
    /// </summary>
    public const string DataProjectFile = "src/PromptToPixels.Data/PromptToPixels.Data.csproj";

    /// <summary>
    /// The folder of the generated EF Core model, relative to the root, with forward slashes. Joined to the root with
    /// <see cref="Path.Combine(string, string)"/>. The command also writes this text, a slash, and a file name in its
    /// output lines, so no line holds a full path.
    /// </summary>
    public const string GeneratedModelFolder = "src/PromptToPixels.Data/Persistence/Generated";

    /// <summary>
    /// Walks from <paramref name="startDirectory"/> up through its parents and returns the first folder for which
    /// <paramref name="fileExists"/> is true for that folder joined with <see cref="SolutionFileName"/>.
    /// </summary>
    /// <remarks>
    /// A trailing separator on <paramref name="startDirectory"/> is accepted, and the result carries none, except when the
    /// marker is in a filesystem root: then the root comes back as written, such as "/" or "C:\".
    /// </remarks>
    /// <param name="startDirectory">The folder to start in, such as the program's own folder.</param>
    /// <param name="fileExists">Tells whether a file exists at a path. It is the only way this method reaches the disk.</param>
    /// <returns>The nearest folder that holds the solution file, or null when no folder from the start upward does.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="startDirectory"/> or <paramref name="fileExists"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="startDirectory"/> is empty.</exception>
    public static string? FindRoot(string startDirectory, Func<string, bool> fileExists)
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

        return null;
    }
}
