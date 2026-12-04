using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests TempRepository, the helper that keeps the scaffold command tests away from the real repository: the search from
/// its start folder, its form without the Data project file, and its cleanup.
/// </summary>
/// <remarks>
/// Interview angle: testing the safety net itself. The command tests trust this helper to stop the root search before it
/// reaches the real repository, so the helper gets tests of its own that run the same search the command runs. They
/// create files only under the test output folder and remove them again.
/// </remarks>
public class TempRepositoryTests
{
    // Proves a search from the start folder with the real File.Exists stops at the helper's own root, so a command
    // started there cannot reach the real repository root.
    [Fact]
    public void Constructor_StartDirectory_FindsOwnRoot()
    {
        using TempRepository repository = new();

        Assert.Equal(repository.Root, RepositoryLocator.FindRoot(repository.StartDirectory, File.Exists));
    }

    // Proves the form without the Data project file has the solution file under its root and no Data project file.
    [Fact]
    public void Constructor_WithoutDataProjectFile_HasSolutionFileOnly()
    {
        using TempRepository repository = new(withDataProjectFile: false);

        Assert.True(
            File.Exists(Path.Combine(repository.Root, RepositoryLocator.SolutionFileName)),
            "The solution file is missing.");
        Assert.False(
            File.Exists(Path.Combine(repository.Root, RepositoryLocator.DataProjectFile)),
            "The Data project file exists.");
    }

    // Proves Dispose removes the whole temporary root.
    [Fact]
    public void Dispose_Folder_IsRemoved()
    {
        TempRepository repository = new();
        string root = repository.Root;

        repository.Dispose();

        Assert.False(Directory.Exists(root), "The temporary root is still there.");
    }
}
