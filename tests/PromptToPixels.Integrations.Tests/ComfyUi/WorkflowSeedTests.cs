using System.Text.Json;
using System.Text.Json.Nodes;

using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests WorkflowSeed.Set: it writes the seed into the named input as plain digits, leaves the rest of the graph equal
/// as JSON, and refuses every malformed graph or argument with its own exception and message.
/// </summary>
/// <remarks>
/// Interview angle: editing a document you don't own without corrupting it. The graph is an export from another tool,
/// so the setter changes exactly one value and proves the rest is untouched by comparing node by node with
/// <c>JsonNode.DeepEquals</c>. It also refuses to "fix" what it doesn't understand: an absent input, a JSON null, and a
/// link to another node each fail with a message that says which, instead of being overwritten. ArgumentException may
/// append the parameter name to its message, so messages are compared with StartsWith and the parameter name separately.
/// </remarks>
public class WorkflowSeedTests
{
    // A hand-written graph with one node whose "seed" input is a number. Used where the committed graph adds nothing.
    private const string MinimalGraph = """{"92":{"inputs":{"seed":5},"class_type":"SeedNode"}}""";

    // The committed graph, read from the build output exactly as the runner will read it.
    private static string CommittedWorkflow()
    {
        return File.ReadAllText(TextToImageWorkflow.GetPath(AppContext.BaseDirectory));
    }

    // The raw JSON text of one input in a graph, so a test can compare the digits that were written, not a parsed value.
    private static string RawInputText(string workflowJson, string nodeId, string inputName)
    {
        using JsonDocument workflow = JsonDocument.Parse(workflowJson);
        return workflow.RootElement.GetProperty(nodeId).GetProperty("inputs").GetProperty(inputName).GetRawText();
    }

    // Calls Set on the "92"/"seed" pair and checks the graph error: an ArgumentException (exact type) naming
    // "workflowJson", whose message starts with the expected text. Returns it for further checks.
    private static ArgumentException AssertGraphError(string workflowJson, string expectedMessage)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(
            "workflowJson",
            () => WorkflowSeed.Set(workflowJson, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, 1));
        Assert.StartsWith(expectedMessage, ex.Message);
        return ex;
    }

    // Proves Set writes the new seed into node 92's "seed" input of the committed graph, as plain digits.
    [Fact]
    public void Set_OnCommittedWorkflow_WritesTheSeed()
    {
        string result = WorkflowSeed.Set(CommittedWorkflow(), TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, 123_456_789);

        Assert.Equal("123456789", RawInputText(result, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName));
    }

    // Proves only the seed changes: the node ids are the same set, every other node is equal as JSON to its original, and
    // node 92 is equal once the seed is removed from both copies, while the seed itself went from the committed literal
    // to the new value. A setter that dropped a node, reordered a link, or touched another input fails here.
    [Fact]
    public void Set_OnCommittedWorkflow_LeavesEverythingElseEqual()
    {
        string original = CommittedWorkflow();
        string result = WorkflowSeed.Set(original, TextToImageWorkflow.SeedNodeId, TextToImageWorkflow.SeedInputName, 42);

        JsonObject before = JsonNode.Parse(original)!.AsObject();
        JsonObject after = JsonNode.Parse(result)!.AsObject();

        // Compared as sorted lists, which is set equality here because a JSON object's keys are unique. Order is not a rule.
        Assert.Equal(
            before.Select(node => node.Key).Order(StringComparer.Ordinal),
            after.Select(node => node.Key).Order(StringComparer.Ordinal));

        foreach (KeyValuePair<string, JsonNode?> node in before)
        {
            if (node.Key != TextToImageWorkflow.SeedNodeId)
            {
                Assert.True(JsonNode.DeepEquals(node.Value, after[node.Key]), $"Node \"{node.Key}\" changed.");
            }
        }

        JsonNode seedNodeBefore = before[TextToImageWorkflow.SeedNodeId]!.DeepClone();
        JsonNode seedNodeAfter = after[TextToImageWorkflow.SeedNodeId]!.DeepClone();
        Assert.Equal(755_918_130_909_409L, seedNodeBefore["inputs"]![TextToImageWorkflow.SeedInputName]!.GetValue<long>());
        Assert.Equal(42L, seedNodeAfter["inputs"]![TextToImageWorkflow.SeedInputName]!.GetValue<long>());

        seedNodeBefore["inputs"]!.AsObject().Remove(TextToImageWorkflow.SeedInputName);
        seedNodeAfter["inputs"]!.AsObject().Remove(TextToImageWorkflow.SeedInputName);
        Assert.True(JsonNode.DeepEquals(seedNodeBefore, seedNodeAfter), "Node 92 changed in more than its seed.");
    }

    // Proves the lowest seeds and long.MaxValue are written digit for digit. Comparing the raw text catches a value that
    // went through a double, which can't hold 9223372036854775807 exactly.
    [Theory]
    [InlineData(0L, "0")]
    [InlineData(1L, "1")]
    [InlineData(9_223_372_036_854_775_807L, "9223372036854775807")]
    public void Set_BoundarySeeds_WrittenDigitForDigit(long seed, string expectedText)
    {
        string result = WorkflowSeed.Set(MinimalGraph, "92", "seed", seed);

        Assert.Equal(expectedText, RawInputText(result, "92", "seed"));
    }

    // Proves a negative seed is an ArgumentOutOfRangeException naming "seed", including long.MinValue, which can't be
    // negated into range.
    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void Set_NegativeSeed_Throws(long seed)
    {
        Assert.Throws<ArgumentOutOfRangeException>("seed", () => WorkflowSeed.Set(MinimalGraph, "92", "seed", seed));
    }

    // Proves a null workflow is an ArgumentNullException naming "workflowJson", not a parse error.
    [Fact]
    public void Set_NullWorkflow_Throws()
    {
        Assert.Throws<ArgumentNullException>("workflowJson", () => WorkflowSeed.Set(null!, "92", "seed", 1));
    }

    // Proves a null node id is an ArgumentNullException naming "nodeId".
    [Fact]
    public void Set_NullNodeId_Throws()
    {
        Assert.Throws<ArgumentNullException>("nodeId", () => WorkflowSeed.Set(MinimalGraph, null!, "seed", 1));
    }

    // Proves an empty node id is an ArgumentException naming "nodeId", rather than a search for a node named "".
    [Fact]
    public void Set_EmptyNodeId_Throws()
    {
        Assert.Throws<ArgumentException>("nodeId", () => WorkflowSeed.Set(MinimalGraph, string.Empty, "seed", 1));
    }

    // Proves a null input name is an ArgumentNullException naming "inputName".
    [Fact]
    public void Set_NullInputName_Throws()
    {
        Assert.Throws<ArgumentNullException>("inputName", () => WorkflowSeed.Set(MinimalGraph, "92", null!, 1));
    }

    // Proves an empty input name is an ArgumentException naming "inputName", rather than a search for an input named "".
    [Fact]
    public void Set_EmptyInputName_Throws()
    {
        Assert.Throws<ArgumentException>("inputName", () => WorkflowSeed.Set(MinimalGraph, "92", string.Empty, 1));
    }

    // Proves text that is not JSON is an ArgumentException with its own message, and the parser's JsonException is kept
    // as the inner exception so the position of the error is not lost. The inner type is checked as assignable, because
    // the parser may throw a type derived from JsonException.
    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("not json")]
    public void Set_InvalidJson_Throws(string workflowJson)
    {
        ArgumentException ex = AssertGraphError(workflowJson, "The workflow is not valid JSON.");

        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    // Proves valid JSON whose root is not an object (an array, a number, a string, or the literal null) is refused with
    // its own message, not with a "no node" error that would point at the wrong problem.
    [Theory]
    [InlineData("[]")]
    [InlineData("5")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    public void Set_JsonThatIsNotAnObject_Throws(string workflowJson)
    {
        AssertGraphError(workflowJson, "The workflow is not a JSON object of node ids to nodes.");
    }

    // Proves a graph without the requested node names that node id in the message.
    [Fact]
    public void Set_MissingNode_Throws()
    {
        AssertGraphError("""{"91":{"inputs":{"seed":5}}}""", "The workflow has no node \"92\".");
    }

    // Proves each way a node can lack an input map gives the same message: the node is a number, it has no "inputs",
    // "inputs" is an array, or "inputs" is null.
    [Theory]
    [InlineData("""{"92":5}""")]
    [InlineData("""{"92":{"class_type":"SeedNode"}}""")]
    [InlineData("""{"92":{"inputs":[]}}""")]
    [InlineData("""{"92":{"inputs":null}}""")]
    public void Set_NodeWithoutInputsObject_Throws(string workflowJson)
    {
        AssertGraphError(workflowJson, "Node \"92\" has no \"inputs\" object.");
    }

    // Proves an input map without the requested input names the input and the node, and is not confused with an input
    // whose value is null (that case has its own message, tested below).
    [Fact]
    public void Set_MissingInput_Throws()
    {
        AssertGraphError("""{"92":{"inputs":{"other":5}}}""", "Node \"92\" has no input \"seed\".");
    }

    // Proves an input that is present but not a number is refused, not overwritten: a link to another node (a
    // two-element array), a quoted number, true, and null. Overwriting a link would silently rewire the graph.
    [Theory]
    [InlineData("""["91",0]""")]
    [InlineData("\"5\"")]
    [InlineData("true")]
    [InlineData("null")]
    public void Set_InputThatIsNotANumber_Throws(string inputJson)
    {
        string workflowJson = """{"92":{"inputs":{"seed":""" + inputJson + "}}}";

        AssertGraphError(workflowJson, "Input \"seed\" of node \"92\" is not a number literal.");
    }

    // Proves a fractional number already in the input is replaced like any other number. The rule is "a number literal is
    // there", not "a valid seed is there".
    [Fact]
    public void Set_FractionalNumber_IsReplaced()
    {
        string result = WorkflowSeed.Set("""{"92":{"inputs":{"seed":1.5}}}""", "92", "seed", 7);

        Assert.Equal("7", RawInputText(result, "92", "seed"));
    }

    // Proves the node id and input name are parameters, not hard-coded: a node id with a colon ("a:1", like the "90:76"
    // ids in the committed graph) and an input named "noise_seed" work, and a second node with the same input is untouched.
    [Fact]
    public void Set_OtherNodeAndInputNames_Work()
    {
        const string graph = """{"a:1":{"inputs":{"noise_seed":3,"steps":20}},"b":{"inputs":{"noise_seed":4}}}""";

        string result = WorkflowSeed.Set(graph, "a:1", "noise_seed", 99);

        Assert.Equal("99", RawInputText(result, "a:1", "noise_seed"));
        Assert.Equal("20", RawInputText(result, "a:1", "steps"));
        Assert.Equal("4", RawInputText(result, "b", "noise_seed"));
    }
}
