using Xunit;

namespace PromptToPixels.Solution.Tests;

/// <summary>
/// Tests SolutionRoot.Find: the marker in the start folder, the walk up from a start folder, null when nothing is found,
/// and one real search from the test output folder.
/// </summary>
/// <remarks>
/// Interview angle: a guard that reads files is only as good as its way to the files. Every scan of this project starts
/// at the folder this search returns, so the search is tested by itself first. It takes "does this file exist?" as a
/// function, so all but one test run on plain path strings, touch no disk, and behave the same on Windows and Linux. The
/// paths start from the root of the test output folder's path and are joined with Path.Combine, so no drive letter or
/// separator is hard-coded. One test uses the real File.Exists to show that the pieces fit together.
/// </remarks>
public class SolutionRootTests
{
    // The root of the path the tests run from, used to build rooted fake paths without naming a drive or a separator.
    private static readonly string FilesystemRoot = Path.GetPathRoot(AppContext.BaseDirectory)!;

    // A fake repository folder and a folder two levels inside it. Neither exists on disk.
    private static readonly string Repo = Path.Combine(FilesystemRoot, "p2p-fake", "repo");
    private static readonly string Project = Path.Combine(Repo, "src", "project");

    // A probe that says the solution file exists exactly in the given folder, comparing whole paths ordinally.
    private static Func<string, bool> MarkerIn(string folder)
    {
        string marker = Path.Combine(folder, SolutionRoot.MarkerFileName);
        return path => string.Equals(path, marker, StringComparison.Ordinal);
    }

    // Proves the start folder itself is checked first: with the marker there, it is returned.
    [Fact]
    public void Find_MarkerInStartFolder_ReturnsStartFolder()
    {
        Assert.Equal(Repo, SolutionRoot.Find(Repo, MarkerIn(Repo)));
    }

    // Proves the walk goes up through the parents: from repo/src/project, the marker two levels up is found.
    [Fact]
    public void Find_MarkerTwoLevelsUp_ReturnsThatFolder()
    {
        Assert.Equal(Repo, SolutionRoot.Find(Project, MarkerIn(Repo)));
    }

    // Proves null comes back when no folder holds the marker, and that the walk ends at the filesystem root instead of
    // looping once it runs out of parents.
    [Fact]
    public void Find_NoMarker_ReturnsNull()
    {
        Assert.Null(SolutionRoot.Find(Project, _ => false));
    }

    // Proves the real search works: from the test output folder with File.Exists, it returns a folder that holds the
    // solution file, whose name is written here as a literal. The test only reads.
    [Fact]
    public void Find_FromTestOutput_FindsTheSolutionFile()
    {
        string? root = SolutionRoot.Find(AppContext.BaseDirectory, File.Exists);

        Assert.NotNull(root);
        Assert.True(
            File.Exists(Path.Combine(root, "PromptToPixels.slnx")),
            "The folder that was found does not hold the solution file.");
    }
}
