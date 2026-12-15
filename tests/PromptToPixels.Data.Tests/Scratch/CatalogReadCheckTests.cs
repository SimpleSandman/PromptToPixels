using System.Globalization;

using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests CatalogReadCheck on sample lines and paths, and uses it to scan every C# file of the test sources: no test reads
/// the server's catalog of databases without asking for one name.
/// </summary>
/// <remarks>
/// Interview angle: a guard test that removes a cause instead of hiding a symptom. A test that reads the whole catalog of
/// databases also sees the scratch databases of every other class that runs at the same time, so it has to run alone or
/// it fails now and then for no fault. With every read asking for one name, no test needs to run alone, and this class
/// keeps it so: it scans the test sources and fails on a read without the filter, naming the file and the line number,
/// never the line. The helper is tested on sample lines and paths first, and a second scan shows that the scan finds the
/// reads that do ask for one name, so a scan that reaches nothing cannot pass. Every sample line that names the catalog
/// builds the name from the helper's constant or from two parts, so the name never stands in one piece in this file and
/// the scan does not report it.
/// </remarks>
public class CatalogReadCheckTests
{
    // The catalog's name in upper case, built from two parts so that this file does not hold it in one piece.
    private const string UpperCaseCatalogName = "PG_" + "DATABASE";

    // A line that reads the catalog of databases and asks for one name.
    private const string FilteredRead =
        "SELECT count(*) FROM " + CatalogReadCheck.CatalogName + " " + CatalogReadCheck.NameFilter;

    // A line that reads the whole catalog of databases.
    private const string UnfilteredRead = "SELECT datname::text FROM " + CatalogReadCheck.CatalogName;

    // The same read with the catalog's name in upper case.
    private const string UpperCaseUnfilteredRead = "SELECT datname::text FROM " + UpperCaseCatalogName;

    // The carriage return and the line feed, built from their numbers so that no escape sequence is typed into this file.
    private const char CarriageReturn = (char)13;
    private const char LineFeed = (char)10;

    // Proves UnfilteredLines reports a one-line text exactly when the line names the catalog and does not hold the filter
    // exactly: the name with the filter is not reported; the name alone, in lower or in upper case, is; the name with LIKE
    // in place of = is; the name with the filter in lower case is; and a line with the filter but without the name is not.
    [Theory]
    [InlineData(FilteredRead, false)]
    [InlineData(UnfilteredRead, true)]
    [InlineData(UpperCaseUnfilteredRead, true)]
    [InlineData("SELECT count(*) FROM " + CatalogReadCheck.CatalogName + " WHERE datname LIKE @name", true)]
    [InlineData("SELECT count(*) FROM " + CatalogReadCheck.CatalogName + " where datname = @name", true)]
    [InlineData("SELECT count(*) FROM jobs " + CatalogReadCheck.NameFilter, false)]
    public void UnfilteredLines_OneLine_ReportsOnlyAReadWithoutTheFilter(string line, bool reported)
    {
        int[] expected = reported ? [1] : [];

        Assert.Equal(expected, CatalogReadCheck.UnfilteredLines(line));
    }

    // Proves the rule is per line: a text with the catalog's name on line 1 and the filter on line 2 reports line 1.
    [Fact]
    public void UnfilteredLines_NameAndFilterOnTwoLines_ReportsTheLineWithTheName()
    {
        string text = "SELECT count(*) FROM " + CatalogReadCheck.CatalogName + LineFeed + CatalogReadCheck.NameFilter;

        int[] expected = [1];
        Assert.Equal(expected, CatalogReadCheck.UnfilteredLines(text));
    }

    // Proves a text with carriage return and line feed endings, with reads of the whole catalog on lines 2 and 4 and a
    // read by name on line 3, reports 2 and 4 in that order. The carriage return left at the end of line 3 does not hide
    // its filter.
    [Fact]
    public void UnfilteredLines_TwoUnfilteredReads_ReportsBothLineNumbersInOrder()
    {
        string text = "SELECT 1" + CarriageReturn + LineFeed
            + UnfilteredRead + CarriageReturn + LineFeed
            + FilteredRead + CarriageReturn + LineFeed
            + UnfilteredRead + CarriageReturn + LineFeed;

        int[] expected = [2, 4];
        Assert.Equal(expected, CatalogReadCheck.UnfilteredLines(text));
    }

    // Proves NamingLines returns every line that names the catalog, a read by name and reads of the whole catalog in lower
    // and in upper case, and leaves out an empty line and a line without the name, which both still count for the numbers.
    [Fact]
    public void NamingLines_Text_ReturnsEveryLineThatNamesTheCatalog()
    {
        string text = FilteredRead + LineFeed
            + LineFeed
            + UnfilteredRead + LineFeed
            + "SELECT 1" + LineFeed
            + UpperCaseUnfilteredRead;

        int[] expected = [1, 3, 5];
        Assert.Equal(expected, CatalogReadCheck.NamingLines(text));
    }

    // Proves no C# file of the test sources, outside bin and obj folders, reads the catalog of databases without the
    // filter by name. The failure lists each such line as the file's path from the repository root with forward slashes,
    // a colon, and the line number, one on a line, and never the text of the line.
    [Fact]
    public void TestSources_CatalogReads_AllFilterByName()
    {
        List<string> hits = [];
        foreach ((string relativePath, string text) in TestSources())
        {
            foreach (int number in CatalogReadCheck.UnfilteredLines(text))
            {
                hits.Add(relativePath + ":" + number.ToString(CultureInfo.InvariantCulture));
            }
        }

        string message = "Lines that read the catalog of databases without the filter by name:" + Environment.NewLine
            + string.Join(Environment.NewLine, hits);
        Assert.True(hits.Count == 0, message);
    }

    // Proves the same scan finds at least one line that names the catalog of databases, so a scan that reaches no file
    // cannot make the test above pass.
    [Fact]
    public void TestSources_CatalogReads_AreFound()
    {
        int namingLines = TestSources().Sum(source => CatalogReadCheck.NamingLines(source.Text).Count);

        Assert.True(namingLines > 0, "The scan of the test sources found no line that names the catalog of databases.");
    }

    // Proves IsScanned takes a C# file outside build output and nothing else: a file in a folder is taken, a file under
    // bin, or deeper under obj, is not, a folder whose name only contains bin is taken, a file of another type is not, and
    // a file named bin.cs is taken, because the file name is not a folder part.
    [Theory]
    [InlineData("tests/A/X.cs", true)]
    [InlineData("tests/A/bin/X.cs", false)]
    [InlineData("tests/A/obj/Debug/X.cs", false)]
    [InlineData("tests/A/Cabinet/X.cs", true)]
    [InlineData("tests/A/X.json", false)]
    [InlineData("tests/A/bin.cs", true)]
    public void IsScanned_RelativePath_TakesOnlyCsFilesOutsideBinAndObj(string relativePath, bool scanned)
    {
        Assert.Equal(scanned, CatalogReadCheck.IsScanned(relativePath));
    }

    // Every C# file of the test sources that IsScanned takes, as its path from the repository root with forward slashes
    // and its text, in ordinal order of the path. The files are picked by their path before any of them is read, so no
    // file in a bin or obj folder is ever read. Fails with a fixed sentence when the repository root is not found.
    private static List<(string RelativePath, string Text)> TestSources()
    {
        string? root = RepositoryLocator.FindRoot(AppContext.BaseDirectory, File.Exists);
        if (root is null)
        {
            Assert.Fail("PromptToPixels.slnx was not found above the test output folder.");
        }

        (string FullPath, string RelativePath)[] picked = Directory
            .GetFiles(Path.Combine(root, "tests"), "*", SearchOption.AllDirectories)
            .Select(file => (FullPath: file, RelativePath: Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(entry => CatalogReadCheck.IsScanned(entry.RelativePath))
            .OrderBy(entry => entry.RelativePath, StringComparer.Ordinal)
            .ToArray();

        return picked.Select(entry => (entry.RelativePath, Text: File.ReadAllText(entry.FullPath))).ToList();
    }
}
