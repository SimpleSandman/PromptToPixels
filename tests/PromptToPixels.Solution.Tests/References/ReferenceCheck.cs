using System.Globalization;

namespace PromptToPixels.Solution.Tests.References;

/// <summary>
/// Compares project files with the rows of a reference table, and finds the files of a host that name its adapter's
/// namespace without being allowed to.
/// </summary>
/// <remarks>
/// It works on values that it is given and reads no file. The compare of references is for equality in both directions, so
/// a row that lists too much fails as well as a project file that holds too much. The adapter's namespace is found as
/// text, so a longer namespace that starts with it is found too, and a type of the adapter that is reached without the
/// full namespace is not.
/// </remarks>
public static class ReferenceCheck
{
    /// <summary>Returns one sentence for each difference between the project files and the rows.</summary>
    /// <param name="files">What each project file says, by the project's name.</param>
    /// <param name="rows">The rows to compare with.</param>
    /// <returns>
    /// The sentences, row by row in the order of the rows, then one for each project without a row in ordinal order of the
    /// name. Empty when nothing differs. A reference that a project file holds twice counts once.
    /// </returns>
    public static IReadOnlyList<string> Differences(
        IReadOnlyDictionary<string, ProjectFileFacts> files,
        IReadOnlyList<ProjectRule> rows)
    {
        List<string> sentences = [];
        foreach (ProjectRule row in rows)
        {
            if (!files.TryGetValue(row.Name, out ProjectFileFacts? facts))
            {
                sentences.Add($"{row.Name} has a row and no project file.");
                continue;
            }

            foreach (string name in facts.ProjectNames.Except(row.References, StringComparer.Ordinal))
            {
                sentences.Add($"{row.Name} references {name}, and its row does not list it.");
            }

            foreach (string name in row.References.Except(facts.ProjectNames, StringComparer.Ordinal))
            {
                sentences.Add($"{row.Name} does not reference {name}, and its row lists it.");
            }

            if (!row.AllowsPackages)
            {
                foreach (string id in facts.PackageIds.Distinct(StringComparer.Ordinal))
                {
                    sentences.Add($"{row.Name} references the package {id}, and its row allows none.");
                }
            }
        }

        HashSet<string> rowNames = new(rows.Select(row => row.Name), StringComparer.Ordinal);
        foreach (string name in files.Keys.Where(name => !rowNames.Contains(name)).Order(StringComparer.Ordinal))
        {
            sentences.Add($"{name} has a project file and no row.");
        }

        return sentences.AsReadOnly();
    }

    /// <summary>
    /// Returns the lines of code that name the adapter's namespace in a file that is not one of the wiring files.
    /// </summary>
    /// <param name="rule">
    /// The project's row. With no list of wiring files (null) every file may name the namespace, and with an empty list no
    /// file may.
    /// </param>
    /// <param name="files">
    /// The project's files, each as its path from the project's folder with forward slashes and its text.
    /// </param>
    /// <returns>
    /// One entry for each such line, as the path, a colon, and the line number, in the order of the files. The whole path is
    /// compared with the wiring files, so a file of the same name in a subfolder is not a wiring file. A comment line is
    /// skipped.
    /// </returns>
    public static IReadOnlyList<string> HostViolations(
        ProjectRule rule,
        IReadOnlyList<(string RelativePath, string Text)> files)
    {
        if (rule.AdapterNamespace is null || rule.WiringFiles is null)
        {
            return [];
        }

        List<string> violations = [];
        foreach ((string relativePath, string text) in files)
        {
            if (rule.WiringFiles.Contains(relativePath, StringComparer.Ordinal))
            {
                continue;
            }

            IReadOnlyList<int> numbers = SourceText.LineNumbers(
                text,
                line => !SourceText.IsCommentLine(line) && line.Contains(rule.AdapterNamespace, StringComparison.Ordinal));
            foreach (int number in numbers)
            {
                violations.Add(relativePath + ":" + number.ToString(CultureInfo.InvariantCulture));
            }
        }

        return violations.AsReadOnly();
    }
}
