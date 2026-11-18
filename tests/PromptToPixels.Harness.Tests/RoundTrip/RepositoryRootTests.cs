using PromptToPixels.Harness.RoundTrip;

using Xunit;

namespace PromptToPixels.Harness.Tests.RoundTrip;

/// <summary>
/// Tests RepositoryRoot.Find: the walk up from a start folder, which folder wins, trailing separators, a marker in a
/// filesystem root, the not-found message, argument checks, and one real search from the test output folder.
/// </summary>
/// <remarks>
/// Interview angle: injecting the file system as a function. Find takes "does this file exist?" as a parameter, so all
/// but one test run on plain path strings with a fake probe, touch no disk, and behave the same on Windows and Linux. The
/// paths start from the root of the test output folder's path and are joined with Path.Combine, so no drive letter or
/// separator is hard-coded. One test uses the real File.Exists to prove the pieces fit together.
/// </remarks>
public class RepositoryRootTests
{
    // The root of the path the tests run from, used to build rooted fake paths without naming a drive or a separator.
    private static readonly string Root = Path.GetPathRoot(AppContext.BaseDirectory)!;

    // A fake repository folder and two folders inside it. None of them exists on disk.
    private static readonly string Repo = Path.Combine(Root, "p2p-fake", "repo");
    private static readonly string Src = Path.Combine(Repo, "src");
    private static readonly string Project = Path.Combine(Src, "project");

    // A probe that says the solution file exists exactly in the given folders, comparing whole paths ordinally.
    private static Func<string, bool> MarkerIn(params string[] folders)
    {
        HashSet<string> markers = new(
            folders.Select(folder => Path.Combine(folder, RepositoryRoot.SolutionFileName)),
            StringComparer.Ordinal);
        return markers.Contains;
    }

    // Proves the start folder itself is checked first: with the marker there, it is returned.
    [Fact]
    public void Find_MarkerInStartFolder()
    {
        Assert.Equal(Repo, RepositoryRoot.Find(Repo, MarkerIn(Repo)));
    }

    // Proves the walk goes up through the parents: from repo/src/project, the marker two levels up is found.
    [Fact]
    public void Find_MarkerTwoLevelsUp()
    {
        Assert.Equal(Repo, RepositoryRoot.Find(Project, MarkerIn(Repo)));
    }

    // Proves the nearest folder wins: with markers in repo and repo/src, a start in repo/src/project returns repo/src.
    [Fact]
    public void Find_NearestFolderWins()
    {
        Assert.Equal(Src, RepositoryRoot.Find(Project, MarkerIn(Repo, Src)));
    }

    // Proves "not found" is an InvalidOperationException with exactly the documented message, which holds no path, and
    // that the walk ends instead of looping once it runs out of parents.
    [Fact]
    public void Find_NoMarker_Throws()
    {
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => RepositoryRoot.Find(Project, _ => false));

        Assert.Equal("PromptToPixels.slnx was not found in the start folder or any folder above it.", ex.Message);
    }

    // Proves a start folder with a trailing separator is accepted, and the returned folder has no trailing separator.
    [Fact]
    public void Find_TrailingSeparator_Accepted()
    {
        Assert.Equal(Repo, RepositoryRoot.Find(Repo + Path.DirectorySeparatorChar, MarkerIn(Repo)));
    }

    // Proves the root itself is probed before the walk stops: with the marker only in the root and the start one level
    // below it, the root is returned, written as Path.GetPathRoot gives it.
    [Fact]
    public void Find_MarkerAtFilesystemRoot_ReturnsTheRoot()
    {
        string start = Path.Combine(Root, "p2p-fake");

        Assert.Equal(Root, RepositoryRoot.Find(start, MarkerIn(Root)));
    }

    // Proves a null start folder is an ArgumentNullException naming "startDirectory".
    [Fact]
    public void Find_NullStart_Throws()
    {
        Assert.Throws<ArgumentNullException>("startDirectory", () => RepositoryRoot.Find(null!, MarkerIn(Repo)));
    }

    // Proves an empty start folder is an ArgumentException naming "startDirectory": an empty string names no folder.
    [Fact]
    public void Find_EmptyStart_Throws()
    {
        Assert.Throws<ArgumentException>("startDirectory", () => RepositoryRoot.Find(string.Empty, MarkerIn(Repo)));
    }

    // Proves a null probe is an ArgumentNullException naming "fileExists", before any folder is walked.
    [Fact]
    public void Find_NullProbe_Throws()
    {
        Assert.Throws<ArgumentNullException>("fileExists", () => RepositoryRoot.Find(Repo, null!));
    }

    // Proves the real search works: from the test output folder with File.Exists, it returns a folder that holds the
    // solution file, has no trailing separator, and contains the test output folder.
    [Fact]
    public void Find_FromTestOutput_FindsTheRepo()
    {
        string root = RepositoryRoot.Find(AppContext.BaseDirectory, File.Exists);

        Assert.True(File.Exists(Path.Combine(root, RepositoryRoot.SolutionFileName)), $"No solution file in {root}.");
        Assert.False(Path.EndsInDirectorySeparator(root), $"{root} ends with a separator.");
        Assert.StartsWith(root + Path.DirectorySeparatorChar, AppContext.BaseDirectory, StringComparison.Ordinal);
    }
}
