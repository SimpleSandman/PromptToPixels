using System.Text.Json;

using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests TextToImageWorkflow: the path it builds reaches the copied graph, the seed node and input it names exist in
/// that graph, and a missing base directory is refused.
/// </summary>
/// <remarks>
/// Interview angle: one source of truth for magic strings. The file name, node id "92", and input "seed" are needed by
/// the code that sets the seed and by the tests that check the graph. Keeping them in one class, and testing them
/// against the real committed file, means a re-exported graph with renumbered nodes fails here with a clear message
/// instead of producing a request that ComfyUI rejects at run time.
/// </remarks>
public class TextToImageWorkflowTests
{
    // Proves GetPath, given the test output folder, points at the graph the build copied there. If the folder layout or
    // the file name changed on one side only, the file would not be found.
    [Fact]
    public void GetPath_FromTestOutput_FileExists()
    {
        string path = TextToImageWorkflow.GetPath(AppContext.BaseDirectory);

        Assert.True(File.Exists(path), $"No workflow file at {path}.");
    }

    // Proves the node SeedNodeId names is a "SeedNode" and its SeedInputName input is a JSON number, so
    // WorkflowSeed.Set can replace it with these two constants.
    [Fact]
    public void CommittedGraph_HasSeedNodeAndNumberInput()
    {
        using JsonDocument workflow = JsonDocument.Parse(File.ReadAllText(TextToImageWorkflow.GetPath(AppContext.BaseDirectory)));

        Assert.True(
            workflow.RootElement.TryGetProperty(TextToImageWorkflow.SeedNodeId, out JsonElement node),
            $"The workflow has no node \"{TextToImageWorkflow.SeedNodeId}\".");
        Assert.Equal("SeedNode", node.GetProperty("class_type").GetString());
        Assert.Equal(JsonValueKind.Number, node.GetProperty("inputs").GetProperty(TextToImageWorkflow.SeedInputName).ValueKind);
    }

    // Proves a null base directory is an ArgumentNullException naming "baseDirectory", not a path built from nothing.
    [Fact]
    public void GetPath_NullBaseDirectory_Throws()
    {
        Assert.Throws<ArgumentNullException>("baseDirectory", () => TextToImageWorkflow.GetPath(null!));
    }

    // Proves an empty base directory is an ArgumentException naming "baseDirectory": an empty string names no folder.
    [Fact]
    public void GetPath_EmptyBaseDirectory_Throws()
    {
        Assert.Throws<ArgumentException>("baseDirectory", () => TextToImageWorkflow.GetPath(string.Empty));
    }
}
