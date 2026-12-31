using Xunit;

namespace PromptToPixels.Solution.Tests.References;

/// <summary>
/// Tests ProjectFileReferences on literal project XML with made-up names: how a project's name is cut from a path, that
/// the two lists stay apart and are sorted, and what is left out of them.
/// </summary>
/// <remarks>
/// Interview angle: reading a build file as data. A project file is XML, so its references can be read without running a
/// build, and a rule about references becomes a compare of two lists. The paths in these files hold backslashes even when
/// the tests run on Linux, where a backslash separates nothing, so the cut at both separators has rows of its own.
/// </remarks>
public class ProjectFileReferencesTests
{
    // Wraps one item group's content in a project element.
    private static string Project(string items)
    {
        return "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" + items + "</ItemGroup></Project>";
    }

    // Proves the project's name is the last part of the path without the extension, for a path with backslashes, a path
    // with slashes, and a bare file name.
    [Theory]
    [InlineData(@"..\A\A.csproj")]
    [InlineData("../A/A.csproj")]
    [InlineData("A.csproj")]
    public void ProjectNames_IncludePath_GivesTheFileNameWithoutExtension(string include)
    {
        string projectXml = Project("<ProjectReference Include=\"" + include + "\" />");

        string[] expected = ["A"];
        Assert.Equal(expected, ProjectFileReferences.ProjectNames(projectXml));
    }

    // Proves the two lists stay apart and are sorted: a file with two project references and two package references, each
    // pair written in reverse order, gives each list its own two entries in ordinal order.
    [Fact]
    public void Lists_FileWithProjectsAndPackages_AreSeparateAndSorted()
    {
        string projectXml = Project(
            @"<ProjectReference Include=""..\B\B.csproj"" /><ProjectReference Include=""..\A\A.csproj"" />"
            + @"<PackageReference Include=""Y"" /><PackageReference Include=""X"" />");

        string[] expectedProjects = ["A", "B"];
        string[] expectedPackages = ["X", "Y"];
        Assert.Equal(expectedProjects, ProjectFileReferences.ProjectNames(projectXml));
        Assert.Equal(expectedPackages, ProjectFileReferences.PackageIds(projectXml));
    }

    // Proves a project file with a property group only gives two empty lists.
    [Fact]
    public void Lists_FileWithNoReference_AreEmpty()
    {
        const string projectXml =
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>";

        Assert.Empty(ProjectFileReferences.ProjectNames(projectXml));
        Assert.Empty(ProjectFileReferences.PackageIds(projectXml));
    }

    // Proves an element without an Include attribute is left out: a package reference with Update only is in neither list
    // and does not throw.
    [Fact]
    public void Lists_ElementWithoutInclude_IsLeftOut()
    {
        string projectXml = Project("<PackageReference Update=\"X\" PrivateAssets=\"all\" />");

        Assert.Empty(ProjectFileReferences.ProjectNames(projectXml));
        Assert.Empty(ProjectFileReferences.PackageIds(projectXml));
    }
}
