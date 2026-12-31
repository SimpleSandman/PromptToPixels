using System.Xml.Linq;

namespace PromptToPixels.Solution.Tests.References;

/// <summary>Reads from a project file's XML which projects and which packages it references.</summary>
/// <remarks>
/// It reads a text and never a file. Elements are matched by local name and attributes by exact name, and every compare is
/// ordinal. It sees only what the project file itself says, so a reference that a shared props file adds is not in either
/// list. An <c>Include</c> is read as one path: when it lists several with semicolons, only the last one counts.
/// </remarks>
public static class ProjectFileReferences
{
    // The end of a project file's name, which a project's name does not have.
    private const string ProjectFileExtension = ".csproj";

    /// <summary>Returns the names of the projects that a project file references.</summary>
    /// <param name="projectXml">The text of a project file.</param>
    /// <returns>
    /// For every <c>ProjectReference</c> with an <c>Include</c>, the file name in it without <c>.csproj</c>, in ordinal
    /// order. The path may be written with slashes or with backslashes. An element without an <c>Include</c> is left out.
    /// </returns>
    public static IReadOnlyList<string> ProjectNames(string projectXml)
    {
        return Includes(projectXml, "ProjectReference").Select(ProjectName).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Returns the ids of the packages that a project file references.</summary>
    /// <param name="projectXml">The text of a project file.</param>
    /// <returns>
    /// The <c>Include</c> of every <c>PackageReference</c> that has one, in ordinal order. An element without an
    /// <c>Include</c>, such as one with <c>Update</c>, is left out.
    /// </returns>
    public static IReadOnlyList<string> PackageIds(string projectXml)
    {
        return Includes(projectXml, "PackageReference").Order(StringComparer.Ordinal).ToArray();
    }

    // The Include value of every element with the given local name that has one.
    private static IEnumerable<string> Includes(string projectXml, string elementName)
    {
        return XDocument
            .Parse(projectXml)
            .Descendants()
            .Where(element => string.Equals(element.Name.LocalName, elementName, StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute("Include"))
            .OfType<string>();
    }

    // The last part of a path, cut at both separators, without the extension of a project file. The cut is made by hand,
    // because the paths in the project files hold backslashes and the tests also run where a backslash separates nothing.
    private static string ProjectName(string include)
    {
        string fileName = include[(include.LastIndexOfAny(['/', '\\']) + 1)..];
        return fileName.EndsWith(ProjectFileExtension, StringComparison.Ordinal)
            ? fileName[..^ProjectFileExtension.Length]
            : fileName;
    }
}
