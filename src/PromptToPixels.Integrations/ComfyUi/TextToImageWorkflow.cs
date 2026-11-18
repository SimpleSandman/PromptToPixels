namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Names the committed text-to-image workflow graph and its seed input, and builds the graph's path.
/// </summary>
/// <remarks>
/// The project file copies <c>ComfyUi\Workflows\**</c> to the build output, so the graph sits under the output folder
/// of this project and of every project that references it. <see cref="GetPath"/> builds that path from a base
/// directory the caller chooses, usually <see cref="AppContext.BaseDirectory"/>, and does not check that the file
/// exists. The node id and input name are kept here, next to the file name, so code that sets the seed with
/// <see cref="WorkflowSeed.Set"/> and tests that check the graph use the same values.
/// </remarks>
public static class TextToImageWorkflow
{
    /// <summary>The graph's file name.</summary>
    public const string FileName = "text-to-image.json";

    /// <summary>The id of the graph's "SeedNode" node. The KSampler reads its seed through a link to this node.</summary>
    public const string SeedNodeId = "92";

    /// <summary>The input of the seed node that holds the seed as a number literal.</summary>
    public const string SeedInputName = "seed";

    // The folders under the output folder, as laid out in the source project.
    private const string ComfyUiFolder = "ComfyUi";
    private const string WorkflowsFolder = "Workflows";

    /// <summary>Returns <paramref name="baseDirectory"/> joined with ComfyUi, Workflows, and <see cref="FileName"/>.</summary>
    /// <param name="baseDirectory">The folder the copied graph sits under, such as <see cref="AppContext.BaseDirectory"/>.</param>
    /// <returns>The path. The file is not opened or checked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseDirectory"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseDirectory"/> is empty.</exception>
    public static string GetPath(string baseDirectory)
    {
        // An empty base names no folder, so there is nothing meaningful to join the graph's location to.
        ArgumentException.ThrowIfNullOrEmpty(baseDirectory);

        // Path.Combine rather than a hard-coded separator, because the tests also run in a Linux container.
        return Path.Combine(baseDirectory, ComfyUiFolder, WorkflowsFolder, FileName);
    }
}
