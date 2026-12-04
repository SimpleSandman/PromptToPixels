using PromptToPixels.Data.Scaffolding;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Reads the files of a generated model folder into the same type the scaffolder's result uses, so the two can be
/// compared with <see cref="GeneratedModelComparison.Compare"/>.
/// </summary>
public static class GeneratedModelFolder
{
    /// <summary>Reads every file directly in a folder.</summary>
    /// <param name="directory">The folder to read.</param>
    /// <returns>
    /// One file for each file directly in the folder, with its file name and its text as <see cref="File.ReadAllText(string)"/>
    /// reads it, sorted by name with an ordinal comparison. Subfolders are left out. An empty list when the folder does not
    /// exist, so a model that was never written compares as four missing files.
    /// </returns>
    public static IReadOnlyList<GeneratedFile> Read(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(directory)
            .Select(path => new GeneratedFile(Path.GetFileName(path), File.ReadAllText(path)))
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ToArray();
    }
}
