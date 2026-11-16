using System.Text.Json;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Guards the content policy on the committed workflow graph, ComfyUi/Workflows/text-to-image.json, read from the
/// build output exactly as the client would send it.
/// </summary>
/// <remarks>
/// Interview angle: policy as a regression test. The graph's prompt text was reviewed once, by hand. These tests make
/// the two rules that review checked permanent: the positive prompt carries the rating tag "safe", and the negative
/// prompt carries the tags that steer away from anything outside it. A later edit to the graph that drops one of
/// those, or moves one to the wrong side, fails the build instead of relying on someone to notice. The tests also pin
/// the node ids and class types the rules depend on, so a re-exported graph with renumbered nodes fails here first,
/// with a clear message, rather than passing because the node being checked no longer exists.
/// </remarks>
public class WorkflowPolicyTests
{
    // Node ids in the committed graph. Node 90 is a subgraph, and the nodes inside it appear as "90:<id>".
    private const string SeedNodeId = "92";
    private const string PositivePromptNodeId = "90:77";
    private const string NegativePromptNodeId = "90:75";

    // Reads the committed workflow graph. The Integrations csproj copies ComfyUi\Workflows\** to its output, and the
    // project reference brings it next to the test binary.
    private static JsonDocument ReadWorkflow()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ComfyUi", "Workflows", "text-to-image.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    // The node with the given id. Fails the test, naming the id, when the graph doesn't have it.
    private static JsonElement GetNode(JsonDocument workflow, string nodeId)
    {
        Assert.True(workflow.RootElement.TryGetProperty(nodeId, out JsonElement node), $"The workflow has no node \"{nodeId}\".");
        return node;
    }

    // The tags of a node's prompt text: the comma-separated parts of inputs.text, trimmed. Tags are compared exactly,
    // so "safe" does not match a longer tag that merely contains it.
    private static string[] GetTags(string nodeId)
    {
        using JsonDocument workflow = ReadWorkflow();
        string text = GetNode(workflow, nodeId).GetProperty("inputs").GetProperty("text").GetString()!;
        return text.Split(',', StringSplitOptions.TrimEntries);
    }

    // Proves the nodes the other tests and the client rely on exist with the expected class types: the seed node, the
    // two prompt encoders, and the image saver.
    [Theory]
    [InlineData("92", "SeedNode")]
    [InlineData("90:77", "CLIPTextEncode")]
    [InlineData("90:75", "CLIPTextEncode")]
    [InlineData("46", "SaveImage")]
    public void Graph_HasNodeWithClassType(string nodeId, string expectedClassType)
    {
        using JsonDocument workflow = ReadWorkflow();

        Assert.Equal(expectedClassType, GetNode(workflow, nodeId).GetProperty("class_type").GetString());
    }

    // Proves the seed input is a plain number literal, not a link to another node or a string, so it can later be
    // replaced with a new value. The test accepts a non-negative whole number that fits in 64 bits; a fraction, a
    // negative value, or a quoted number fails.
    [Fact]
    public void SeedNode_Seed_IsWholeNumber()
    {
        using JsonDocument workflow = ReadWorkflow();
        JsonElement seed = GetNode(workflow, SeedNodeId).GetProperty("inputs").GetProperty("seed");

        Assert.Equal(JsonValueKind.Number, seed.ValueKind);
        Assert.True(seed.TryGetUInt64(out _), $"The seed {seed.GetRawText()} is not a non-negative whole number that fits in 64 bits.");
    }

    // Proves the positive prompt carries the rating tag "safe", the only rating in the project's scope.
    [Fact]
    public void PositivePrompt_HasSafeTag()
    {
        Assert.Contains("safe", GetTags(PositivePromptNodeId));
    }

    // Proves the negative prompt carries each tag that steers the model away from content outside the "safe" rating.
    [Theory]
    [InlineData("sensitive")]
    [InlineData("nsfw")]
    [InlineData("explicit")]
    public void NegativePrompt_HasExclusionTag(string tag)
    {
        Assert.Contains(tag, GetTags(NegativePromptNodeId));
    }

    // Proves none of the exclusion tags is in the positive prompt, where it would ask for exactly what the negative
    // prompt is meant to keep out.
    [Theory]
    [InlineData("sensitive")]
    [InlineData("nsfw")]
    [InlineData("explicit")]
    public void PositivePrompt_LacksExclusionTag(string tag)
    {
        Assert.DoesNotContain(tag, GetTags(PositivePromptNodeId));
    }

    // Proves "safe" is not in the negative prompt, where it would steer the model away from the one rating in scope.
    [Fact]
    public void NegativePrompt_LacksSafeTag()
    {
        Assert.DoesNotContain("safe", GetTags(NegativePromptNodeId));
    }
}
