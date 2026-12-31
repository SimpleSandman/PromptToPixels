namespace PromptToPixels.Solution.Tests;

/// <summary>Reads the files of the repository that a guard scans, in place and without changing them.</summary>
/// <remarks>
/// It has no test of its own. Every scan built on it has a control that fails when the read reaches nothing.
/// </remarks>
public static class SourceFiles
{
    /// <summary>Reads every picked file under a folder, at any depth.</summary>
    /// <remarks>
    /// The files are picked by their path before any of them is read, so a file that is not picked, such as one in a bin or
    /// obj folder, is never opened.
    /// </remarks>
    /// <param name="root">The repository root.</param>
    /// <param name="folder">
    /// The folder to list, as a path from the root with forward slashes. An empty text means the root itself.
    /// </param>
    /// <param name="isPicked">
    /// Tells whether a file is read. It gets the file's path from the root, written with forward slashes.
    /// </param>
    /// <returns>
    /// Each picked file as its path from the root with forward slashes and its text, in ordinal order of the path.
    /// </returns>
    public static IReadOnlyList<(string RelativePath, string Text)> Read(string root, string folder, Func<string, bool> isPicked)
    {
        (string FullPath, string RelativePath)[] picked = Directory
            .GetFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)
            .Select(file => (FullPath: file, RelativePath: Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(entry => isPicked(entry.RelativePath))
            .OrderBy(entry => entry.RelativePath, StringComparer.Ordinal)
            .ToArray();

        return picked.Select(entry => (entry.RelativePath, Text: File.ReadAllText(entry.FullPath))).ToList();
    }
}
