using Xunit;

namespace PromptToPixels.Solution.Tests.References;

/// <summary>
/// Tests ReferenceCheck on made-up projects: each kind of difference between a project file and its row, and which lines
/// of a host count as naming its adapter's namespace.
/// </summary>
/// <remarks>
/// Interview angle: a dependency rule that points both ways. A check that only looked for forbidden references would let
/// the table go stale, because a row could list what no project uses any more. Comparing for equality keeps the table a
/// true picture of the code. Each test here breaks one thing and expects exactly one sentence, and the cases that must
/// stay silent stand beside the ones that must speak, so a check that always complained would fail too.
/// </remarks>
public class ReferenceCheckTests
{
    // A core that references nothing and may use no package, and an adapter that references the core.
    private static readonly ProjectRule Core = new("Shop.Core", "core", [], false, null, null);
    private static readonly ProjectRule Store = new("Shop.Store", "adapter", ["Shop.Core"], true, null, null);
    private static readonly ProjectRule[] Rows = [Core, Store];

    // A host that may name the namespace of its adapter in one file only.
    private static readonly ProjectRule Host =
        new("Shop.Web", "host", ["Shop.Core", "Shop.Store"], true, "Shop.Store", ["Program.cs"]);

    // The two project files as the rows want them. Each test replaces, adds, or removes one.
    private static Dictionary<string, ProjectFileFacts> MatchingFiles()
    {
        return new Dictionary<string, ProjectFileFacts>(StringComparer.Ordinal)
        {
            ["Shop.Core"] = new([], []),
            ["Shop.Store"] = new(["Shop.Core"], []),
        };
    }

    // Proves two projects whose references equal their rows give no sentence. It is the control for the tests below, which
    // each start from these files.
    [Fact]
    public void Differences_FilesEqualTheTable_ReportsNothing()
    {
        Assert.Empty(ReferenceCheck.Differences(MatchingFiles(), Rows));
    }

    // Proves a reference that the project's row does not list gives one sentence that names both projects.
    [Fact]
    public void Differences_ReferenceNotInTheTable_IsReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files["Shop.Core"] = new(["Shop.Store"], []);

        string[] expected = ["Shop.Core references Shop.Store, and its row does not list it."];
        Assert.Equal(expected, ReferenceCheck.Differences(files, Rows));
    }

    // Proves a reference that the row lists and the project file does not hold gives one sentence that names both.
    [Fact]
    public void Differences_ListedReferenceMissingInTheFile_IsReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files["Shop.Store"] = new([], []);

        string[] expected = ["Shop.Store does not reference Shop.Core, and its row lists it."];
        Assert.Equal(expected, ReferenceCheck.Differences(files, Rows));
    }

    // Proves a project file without a row gives one sentence, so a new project needs a row before the tests pass.
    [Fact]
    public void Differences_ProjectWithoutARow_IsReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files["Shop.Extra"] = new([], []);

        string[] expected = ["Shop.Extra has a project file and no row."];
        Assert.Equal(expected, ReferenceCheck.Differences(files, Rows));
    }

    // Proves a row without a project file gives one sentence, so a row that outlived its project fails.
    [Fact]
    public void Differences_RowWithoutAProject_IsReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files.Remove("Shop.Store");

        string[] expected = ["Shop.Store has a row and no project file."];
        Assert.Equal(expected, ReferenceCheck.Differences(files, Rows));
    }

    // Proves a package in a project whose row allows none gives one sentence that names the package.
    [Fact]
    public void Differences_PackageInAProjectThatAllowsNone_IsReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files["Shop.Core"] = new([], ["Some.Package"]);

        string[] expected = ["Shop.Core references the package Some.Package, and its row allows none."];
        Assert.Equal(expected, ReferenceCheck.Differences(files, Rows));
    }

    // Proves the same package in a project whose row allows packages gives no sentence, so the test above depends on the
    // flag of the row and not on the package.
    [Fact]
    public void Differences_PackageInAnyOtherProject_IsNotReported()
    {
        Dictionary<string, ProjectFileFacts> files = MatchingFiles();
        files["Shop.Store"] = new(["Shop.Core"], ["Some.Package"]);

        Assert.Empty(ReferenceCheck.Differences(files, Rows));
    }

    // Proves a line of code that names the adapter's namespace, or a namespace below it, in a file that is no wiring file
    // is reported as the path, a colon, and the line number. The line stands second in the file.
    [Theory]
    [InlineData("using Shop.Store;")]
    [InlineData("using Shop.Store.Orders;")]
    public void HostViolations_OtherFileNamesTheNamespaceInCode_IsReported(string line)
    {
        string[] expected = ["Orders/OrderEndpoints.cs:2"];
        Assert.Equal(expected, ReferenceCheck.HostViolations(Host, OneFile("Orders/OrderEndpoints.cs", line)));
    }

    // Proves the same line in the wiring file gives nothing, so the test above depends on the file and not on the line.
    [Fact]
    public void HostViolations_WiringFile_IsNotReported()
    {
        Assert.Empty(ReferenceCheck.HostViolations(Host, OneFile("Program.cs", "using Shop.Store;")));
    }

    // Proves a comment line that names the namespace in another file gives nothing. The Api has such a comment, and a
    // sentence about the adapter is no use of it.
    [Fact]
    public void HostViolations_CommentLine_IsNotReported()
    {
        Assert.Empty(ReferenceCheck.HostViolations(
            Host,
            OneFile("Orders/OrderText.cs", "/// The texts equal the stored texts of Shop.Store.")));
    }

    // Proves the whole path is compared: a Program.cs in a subfolder is not the wiring file Program.cs.
    [Fact]
    public void HostViolations_SameFileNameInASubfolder_IsReported()
    {
        string[] expected = ["Jobs/Program.cs:2"];
        Assert.Equal(expected, ReferenceCheck.HostViolations(Host, OneFile("Jobs/Program.cs", "using Shop.Store;")));
    }

    // Proves a row with an adapter namespace and no list of wiring files lets every file name the namespace.
    [Fact]
    public void HostViolations_RowWithEveryFile_ReportsNothing()
    {
        ProjectRule everyFile = Host with { WiringFiles = null };

        Assert.Empty(ReferenceCheck.HostViolations(everyFile, OneFile("Orders/OrderEndpoints.cs", "using Shop.Store;")));
    }

    // A list with one file of two lines: a harmless one, then the given line.
    private static (string RelativePath, string Text)[] OneFile(string relativePath, string line)
    {
        // The line feed, built from its number so that no escape sequence is typed into this file.
        const char lineFeed = (char)10;
        return [(relativePath, "using System;" + lineFeed + line)];
    }
}
