using PromptToPixels.Data.Scaffolding;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// A throwaway repository root under the test output folder, for the tests that run the scaffold command.
/// </summary>
/// <remarks>
/// <para>
/// The scaffold command writes into the root it finds from its start folder. A test that runs it against a server it can
/// reach must never let it find the real repository, so it starts the command from <see cref="StartDirectory"/>, two
/// levels below a folder that holds an empty <c>PromptToPixels.slnx</c> of its own. That folder is nearer than the real
/// root, so the search stops there.
/// </para>
/// <para>
/// The constructor ends by running the real search from <see cref="StartDirectory"/>, and throws when it does not stop at
/// <see cref="Root"/>. So a helper that lost its marker file fails before any command runs, instead of letting the
/// command write into the real repository.
/// </para>
/// </remarks>
public sealed class TempRepository : IDisposable
{
    /// <summary>
    /// Creates the folder, the empty solution file, the start folder, and, unless asked for none, an empty Data project
    /// file, and checks that a search from the start folder stops at this root.
    /// </summary>
    /// <param name="withDataProjectFile">False to leave the Data project file out, for the test of a root without it.</param>
    /// <exception cref="InvalidOperationException">A search from the start folder does not stop at this root.</exception>
    public TempRepository(bool withDataProjectFile = true)
    {
        Root = Path.Combine(AppContext.BaseDirectory, "scaffold-command-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        File.WriteAllBytes(Path.Combine(Root, RepositoryLocator.SolutionFileName), []);

        if (withDataProjectFile)
        {
            string projectFile = Path.Combine(Root, RepositoryLocator.DataProjectFile);
            Directory.CreateDirectory(Path.GetDirectoryName(projectFile)!);
            File.WriteAllBytes(projectFile, []);
        }

        StartDirectory = Path.Combine(Root, "bin", "start");
        Directory.CreateDirectory(StartDirectory);
        GeneratedFolder = Path.Combine(Root, RepositoryLocator.GeneratedModelFolder);

        // The guard. The message holds no path, because it is not needed to understand the failure.
        string? found = RepositoryLocator.FindRoot(StartDirectory, File.Exists);
        if (!string.Equals(found, Root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "A search from the temporary repository's start folder did not stop at its own root.");
        }
    }

    /// <summary>The temporary root: a folder under the test output folder, named with a new GUID.</summary>
    public string Root { get; }

    /// <summary>The folder to start the command from, two levels below <see cref="Root"/>.</summary>
    public string StartDirectory { get; }

    /// <summary>
    /// The folder the command writes the generated files into, under <see cref="Root"/>. The constructor does not create
    /// it.
    /// </summary>
    public string GeneratedFolder { get; }

    /// <summary>Removes the temporary root and everything in it.</summary>
    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
