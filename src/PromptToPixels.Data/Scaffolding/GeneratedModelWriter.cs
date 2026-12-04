using System.Text;

namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// Writes the generated files into their folder, and reports the files in that folder it did not write.
/// </summary>
/// <remarks>
/// <para>
/// This project writes the files itself rather than through the scaffolder's own save method, whose documentation does
/// not say which encoding it writes or what it does with a file that is already there. Here both are fixed: UTF-8 with no
/// byte order mark, the text unchanged, and an existing file replaced.
/// </para>
/// <para>
/// Every argument is checked before anything is created or written. A file in the folder that was not written is neither
/// deleted nor changed. It is only reported, so a file that the scaffolder no longer returns is left for a person to
/// delete. Names are compared with case ignored, because the Windows file system ignores case, so a file that differs
/// from a written name only in case counts as written. Subfolders are not looked into.
/// </para>
/// </remarks>
public static class GeneratedModelWriter
{
    /// <summary>Writes each file into the directory and returns what was written and what else is there.</summary>
    /// <param name="directory">The folder to write into. It is created with its missing parents when it does not exist.</param>
    /// <param name="files">The files to write. At least one, none null, and no two names equal when case is ignored.</param>
    /// <returns>The names written and the names found but not written, each in ordinal order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> or <paramref name="files"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="directory"/> is empty or only white space, or <paramref name="files"/> is empty, holds a null
    /// entry, or holds two names that are equal when case is ignored.
    /// </exception>
    public static GeneratedModelWriteResult Write(string directory, IReadOnlyList<GeneratedFile> files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("The list of generated files is empty.", nameof(files));
        }

        // The written names, with case ignored, both to refuse two names that would be one file on Windows and to tell
        // the files found later apart from the ones written.
        HashSet<string> writtenNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (GeneratedFile? file in files)
        {
            if (file is null)
            {
                throw new ArgumentException("The list of generated files holds a null entry.", nameof(files));
            }

            if (!writtenNames.Add(file.Name))
            {
                throw new ArgumentException(
                    "Two generated files have names that are equal when case is ignored.",
                    nameof(files));
            }
        }

        // Every check has passed, so the disk is touched from here on.
        Directory.CreateDirectory(directory);
        UTF8Encoding encoding = new(false);
        foreach (GeneratedFile file in files)
        {
            File.WriteAllText(Path.Combine(directory, file.Name), file.Text, encoding);
        }

        string[] written = files.Select(file => file.Name).Order(StringComparer.Ordinal).ToArray();
        string[] notGenerated = Directory
            .EnumerateFiles(directory)
            .Select(path => Path.GetFileName(path))
            .Where(name => !writtenNames.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToArray();
        return new GeneratedModelWriteResult(Array.AsReadOnly(written), Array.AsReadOnly(notGenerated));
    }
}
