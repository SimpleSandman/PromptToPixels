using System.Xml.Linq;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Reads a project file's XML and tells whether it references a package, and whether that reference is the private form
/// that lets the project use the package's types without passing the package on.
/// </summary>
/// <remarks>
/// Elements are matched by local name and attributes by exact name, and every compare is ordinal. A project file with two
/// references to the same package counts as neither form, so a second, different line cannot hide behind a correct one.
/// </remarks>
public static class PackageReferenceCheck
{
    /// <summary>
    /// True exactly when the XML holds one <c>PackageReference</c> whose <c>Include</c> is the package id, and that
    /// element has <c>PrivateAssets="all"</c>, no <c>IncludeAssets</c>, <c>ExcludeAssets</c>, or <c>Version</c>
    /// attribute, and no child element.
    /// </summary>
    /// <param name="projectXml">The text of a project file.</param>
    /// <param name="packageId">The package id, compared ordinally.</param>
    /// <returns>Whether the one reference has exactly the private form.</returns>
    public static bool IsPrivateReference(string projectXml, string packageId)
    {
        XElement[] references = ReferencesTo(projectXml, packageId);
        if (references.Length != 1)
        {
            return false;
        }

        XElement reference = references[0];
        return string.Equals((string?)reference.Attribute("PrivateAssets"), "all", StringComparison.Ordinal)
            && reference.Attribute("IncludeAssets") is null
            && reference.Attribute("ExcludeAssets") is null
            && reference.Attribute("Version") is null
            && !reference.HasElements;
    }

    /// <summary>
    /// True exactly when the XML holds one <c>PackageReference</c> whose <c>Include</c> is the package id.
    /// </summary>
    /// <param name="projectXml">The text of a project file.</param>
    /// <param name="packageId">The package id, compared ordinally.</param>
    /// <returns>Whether there is exactly one reference to the package.</returns>
    public static bool HasReference(string projectXml, string packageId)
    {
        return ReferencesTo(projectXml, packageId).Length == 1;
    }

    // Every PackageReference element whose Include equals the package id.
    private static XElement[] ReferencesTo(string projectXml, string packageId)
    {
        return XDocument
            .Parse(projectXml)
            .Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "PackageReference", StringComparison.Ordinal))
            .Where(element => string.Equals((string?)element.Attribute("Include"), packageId, StringComparison.Ordinal))
            .ToArray();
    }
}
