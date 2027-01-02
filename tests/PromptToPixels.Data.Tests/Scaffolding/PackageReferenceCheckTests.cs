using System.Xml.Linq;

using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests PackageReferenceCheck on literal project XML, and uses it to check the three project files that reference EF
/// Core's design package: Data privately, SchemaTool and Data.Tests plainly. Also checks that the Api project file
/// references exactly two packages, and the design package is neither of them.
/// </summary>
/// <remarks>
/// Interview angle: pinning a build decision with a test. Data's reference to the design package is private, so the
/// package does not flow into the projects that reference Data, and the two projects that run the scaffolding code must
/// bring it themselves. These tests pin both halves. The helper is tested on literal XML first, one form per row, so the
/// checks on the real project files rest on a helper that is known to tell the forms apart. The real files are read in
/// place under the repository root and never changed.
/// </remarks>
public class PackageReferenceCheckTests
{
    // The design package's id.
    private const string DesignPackage = "Microsoft.EntityFrameworkCore.Design";

    // Wraps one item group's content in a project element.
    private static string Project(string items)
    {
        return "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" + items + "</ItemGroup></Project>";
    }

    // Proves IsPrivateReference is true for exactly one form, a single reference to X with PrivateAssets="all" and
    // nothing else, and false without PrivateAssets, with IncludeAssets, with ExcludeAssets, with Version, with
    // PrivateAssets as a child element, with two such references, and with no reference to X.
    [Theory]
    [InlineData("PrivateForm", true)]
    [InlineData("NoPrivateAssets", false)]
    [InlineData("WithIncludeAssets", false)]
    [InlineData("WithExcludeAssets", false)]
    [InlineData("WithVersion", false)]
    [InlineData("PrivateAssetsAsChild", false)]
    [InlineData("TwoReferences", false)]
    [InlineData("NoReferenceToX", false)]
    public void IsPrivateReference_ProjectXml_ReturnsListedResult(string caseName, bool expected)
    {
        string items = caseName switch
        {
            "PrivateForm" => "<PackageReference Include=\"X\" PrivateAssets=\"all\" />",
            "NoPrivateAssets" => "<PackageReference Include=\"X\" />",
            "WithIncludeAssets" => "<PackageReference Include=\"X\" PrivateAssets=\"all\" IncludeAssets=\"runtime\" />",
            "WithExcludeAssets" => "<PackageReference Include=\"X\" PrivateAssets=\"all\" ExcludeAssets=\"compile\" />",
            "WithVersion" => "<PackageReference Include=\"X\" PrivateAssets=\"all\" Version=\"1.0.0\" />",
            "PrivateAssetsAsChild" => "<PackageReference Include=\"X\"><PrivateAssets>all</PrivateAssets></PackageReference>",
            "TwoReferences" =>
                "<PackageReference Include=\"X\" PrivateAssets=\"all\" /><PackageReference Include=\"X\" PrivateAssets=\"all\" />",
            "NoReferenceToX" => "<PackageReference Include=\"Y\" PrivateAssets=\"all\" />",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, PackageReferenceCheck.IsPrivateReference(Project(items), "X"));
    }

    // Proves HasReference is true when one PackageReference names X and false when none does.
    [Theory]
    [InlineData("OneReference", true)]
    [InlineData("NoReference", false)]
    public void HasReference_ProjectXml_ReturnsListedResult(string caseName, bool expected)
    {
        string items = caseName switch
        {
            "OneReference" => "<PackageReference Include=\"X\" />",
            "NoReference" => "<PackageReference Include=\"Y\" />",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(expected, PackageReferenceCheck.HasReference(Project(items), "X"));
    }

    // Proves the Data project file, read in place, references the design package privately, so the package does not
    // flow into the projects that reference Data.
    [Fact]
    public void DataProjectFile_DesignReference_IsPrivate()
    {
        string projectXml = File.ReadAllText(Path.Combine(RepositoryRoot(), RepositoryLocator.DataProjectFile));

        Assert.True(
            PackageReferenceCheck.IsPrivateReference(projectXml, DesignPackage),
            "The Data project file does not reference " + DesignPackage + " in the private form.");
    }

    // Proves the SchemaTool and Data.Tests project files, read in place, each reference the design package, which they
    // need because Data's reference does not flow to them.
    [Theory]
    [InlineData("src/PromptToPixels.SchemaTool/PromptToPixels.SchemaTool.csproj")]
    [InlineData("tests/PromptToPixels.Data.Tests/PromptToPixels.Data.Tests.csproj")]
    public void ProjectFile_DesignReference_IsPresent(string projectFile)
    {
        string projectXml = File.ReadAllText(Path.Combine(RepositoryRoot(), projectFile));

        Assert.True(
            PackageReferenceCheck.HasReference(projectXml, DesignPackage),
            projectFile + " does not reference " + DesignPackage + ".");
    }

    // Proves the Api project file, read in place, holds exactly two PackageReference elements, in this order: the JWT bearer
    // handler, and the package that the handler's reference alone would restore in a version with a known vulnerability.
    // Neither has a Version attribute, because Directory.Packages.props sets the versions. So the project references no
    // design package either: Data's private reference does not flow to it, and it brings none of its own.
    [Fact]
    public void ApiProjectFile_PackageReferences_AreJwtBearerAndCryptographyOnly()
    {
        string projectXml = File.ReadAllText(
            Path.Combine(RepositoryRoot(), "src/PromptToPixels.Api/PromptToPixels.Api.csproj"));

        XElement[] packageReferences = XDocument
            .Parse(projectXml)
            .Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "PackageReference", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(
            ["Microsoft.AspNetCore.Authentication.JwtBearer", "Microsoft.Bcl.Cryptography"],
            packageReferences.Select(element => (string?)element.Attribute("Include")));
        Assert.All(packageReferences, element => Assert.Null(element.Attribute("Version")));
        Assert.False(
            PackageReferenceCheck.HasReference(projectXml, DesignPackage),
            "The Api project file references " + DesignPackage + ".");
    }

    // The real repository root, found from the test output folder. Fails with a fixed sentence when it is not found.
    private static string RepositoryRoot()
    {
        string? root = RepositoryLocator.FindRoot(AppContext.BaseDirectory, File.Exists);
        if (root is null)
        {
            Assert.Fail("PromptToPixels.slnx was not found above the test output folder.");
        }

        return root;
    }
}
