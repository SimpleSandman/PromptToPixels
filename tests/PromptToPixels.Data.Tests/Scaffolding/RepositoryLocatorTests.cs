using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests RepositoryLocator: its three constants, the walk up from a start folder, which folder wins, trailing separators,
/// a marker in a filesystem root, null when nothing is found, the argument checks, and one real search from the test
/// output folder.
/// </summary>
/// <remarks>
/// Interview angle: injecting the file system as a function. FindRoot takes "does this file exist?" as a parameter, so
/// all but one test run on plain path strings with a fake probe, touch no disk, and behave the same on Windows and Linux.
/// The paths start from the root of the test output folder's path and are joined with Path.Combine, so no drive letter or
/// separator is hard-coded. Not finding the root is a normal answer here, null, because the command turns it into a line
/// of its own. One test uses the real File.Exists to prove the pieces fit together.
/// </remarks>
public class RepositoryLocatorTests
{
    // The root of the path the tests run from, used to build rooted fake paths without naming a drive or a separator.
    private static readonly string FilesystemRoot = Path.GetPathRoot(AppContext.BaseDirectory)!;

    // A fake repository folder and two folders inside it. None of them exists on disk.
    private static readonly string Repo = Path.Combine(FilesystemRoot, "p2p-fake", "repo");
    private static readonly string Src = Path.Combine(Repo, "src");
    private static readonly string Project = Path.Combine(Src, "project");

    // A probe that says the solution file exists exactly in the given folders, comparing whole paths ordinally.
    private static Func<string, bool> MarkerIn(params string[] folders)
    {
        HashSet<string> markers = new(
            folders.Select(folder => Path.Combine(folder, RepositoryLocator.SolutionFileName)),
            StringComparer.Ordinal);
        return markers.Contains;
    }

    // Proves the three constants hold exactly these values, with forward slashes in the two paths.
    [Fact]
    public void Constants_Values_AreLiterals()
    {
        Assert.Equal("PromptToPixels.slnx", RepositoryLocator.SolutionFileName);
        Assert.Equal("src/PromptToPixels.Data/PromptToPixels.Data.csproj", RepositoryLocator.DataProjectFile);
        Assert.Equal("src/PromptToPixels.Data/Persistence/Generated", RepositoryLocator.GeneratedModelFolder);
    }

    // Proves the start folder itself is checked first: with the marker there, it is returned.
    [Fact]
    public void FindRoot_MarkerInStartFolder_ReturnsStartFolder()
    {
        Assert.Equal(Repo, RepositoryLocator.FindRoot(Repo, MarkerIn(Repo)));
    }

    // Proves the walk goes up through the parents: from repo/src/project, the marker two levels up is found.
    [Fact]
    public void FindRoot_MarkerTwoLevelsUp_ReturnsThatFolder()
    {
        Assert.Equal(Repo, RepositoryLocator.FindRoot(Project, MarkerIn(Repo)));
    }

    // Proves the nearest folder wins: with markers in repo and repo/src, a start in repo/src/project returns repo/src.
    // The temporary roots of the command tests rely on this.
    [Fact]
    public void FindRoot_TwoMarkersAbove_ReturnsNearer()
    {
        Assert.Equal(Src, RepositoryLocator.FindRoot(Project, MarkerIn(Repo, Src)));
    }

    // Proves a start folder with a trailing separator is accepted, and the returned folder has no trailing separator.
    [Fact]
    public void FindRoot_TrailingSeparator_ResultHasNone()
    {
        Assert.Equal(Repo, RepositoryLocator.FindRoot(Repo + Path.DirectorySeparatorChar, MarkerIn(Repo)));
    }

    // Proves null comes back when no folder holds the marker, and that the walk ends instead of looping once it runs out
    // of parents.
    [Fact]
    public void FindRoot_NoMarker_ReturnsNull()
    {
        Assert.Null(RepositoryLocator.FindRoot(Project, _ => false));
    }

    // Proves a null start folder is an ArgumentNullException naming "startDirectory".
    [Fact]
    public void FindRoot_NullStart_Throws()
    {
        Assert.Throws<ArgumentNullException>("startDirectory", () => RepositoryLocator.FindRoot(null!, MarkerIn(Repo)));
    }

    // Proves an empty start folder is an ArgumentException naming "startDirectory": an empty string names no folder.
    [Fact]
    public void FindRoot_EmptyStart_Throws()
    {
        Assert.Throws<ArgumentException>("startDirectory", () => RepositoryLocator.FindRoot(string.Empty, MarkerIn(Repo)));
    }

    // Proves a null probe is an ArgumentNullException naming "fileExists", before any folder is walked.
    [Fact]
    public void FindRoot_NullProbe_Throws()
    {
        Assert.Throws<ArgumentNullException>("fileExists", () => RepositoryLocator.FindRoot(Repo, null!));
    }

    // Proves the real search works: from the test output folder with File.Exists, it returns a folder, and the Data
    // project file exists under it at the relative path the constant gives. The test only reads.
    [Fact]
    public void FindRoot_FromTestOutput_FindsDataProjectFile()
    {
        string? root = RepositoryLocator.FindRoot(AppContext.BaseDirectory, File.Exists);

        Assert.NotNull(root);
        Assert.True(
            File.Exists(Path.Combine(root, RepositoryLocator.DataProjectFile)),
            "The Data project file was not found under the folder that holds the solution file.");
    }

    // Proves the filesystem root itself is probed before the walk stops: with the marker only in the root and the start
    // one level below it, the root is returned exactly as Path.GetPathRoot gave it, with its separator.
    [Fact]
    public void FindRoot_MarkerAtFilesystemRoot_ReturnsTheRoot()
    {
        string start = Path.Combine(FilesystemRoot, "p2p-fake");

        Assert.Equal(FilesystemRoot, RepositoryLocator.FindRoot(start, MarkerIn(FilesystemRoot)));
    }
}
