using System.Text.Json;
using System.Text.Json.Nodes;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Replaces one number-literal input of one node in an API-format workflow graph, such as the seed.
/// </summary>
/// <remarks>
/// <para>
/// Design reason: each submission gets its own seed, so no measured result depends on whether ComfyUI would answer an
/// unchanged graph from a cache. Whether it does is not verified, and this class does not rely on either answer.
/// </para>
/// <para>
/// The input must already hold a JSON number. A link to another node (a two-element array), a string, true or false,
/// or null is refused rather than overwritten, because replacing a link with a literal would silently cut the graph's
/// wiring. Node ids and input names are matched exactly, case included. Every other part of the graph comes back equal
/// as JSON to the input; the text is rebuilt from the parsed graph, so only that JSON equality is promised.
/// </para>
/// <para>
/// Any seed from 0 up is accepted, because the project stores seeds as a signed 64-bit value. No upper limit on the
/// ComfyUI side is checked here.
/// </para>
/// </remarks>
public static class WorkflowSeed
{
    /// <summary>
    /// Returns <paramref name="workflowJson"/> as JSON text with input <paramref name="inputName"/> of node
    /// <paramref name="nodeId"/> set to <paramref name="seed"/>.
    /// </summary>
    /// <param name="workflowJson">The workflow graph: a JSON object that maps node ids to nodes.</param>
    /// <param name="nodeId">The node to change, such as <see cref="TextToImageWorkflow.SeedNodeId"/>. Ids are strings and may contain a colon.</param>
    /// <param name="inputName">The input to replace, such as <see cref="TextToImageWorkflow.SeedInputName"/>.</param>
    /// <param name="seed">The new value, written as plain digits. Must be zero or greater.</param>
    /// <returns>The changed graph as JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workflowJson"/>, <paramref name="nodeId"/>, or <paramref name="inputName"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seed"/> is negative.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="nodeId"/> or <paramref name="inputName"/> is empty, or the graph is not valid JSON, is not a JSON
    /// object, has no such node, has a node without an "inputs" object, has no such input, or holds something other
    /// than a number in it. Every graph problem names "workflowJson" as the parameter.
    /// </exception>
    public static string Set(string workflowJson, string nodeId, string inputName, long seed)
    {
        // Argument checks first, so a bad call fails the same way whatever the graph contains.
        ArgumentNullException.ThrowIfNull(workflowJson);
        ArgumentException.ThrowIfNullOrEmpty(nodeId);
        ArgumentException.ThrowIfNullOrEmpty(inputName);
        ArgumentOutOfRangeException.ThrowIfNegative(seed);

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(workflowJson);
        }
        catch (JsonException ex)
        {
            // Same wording as ComfyUiClient uses for a workflow it can't send, with the parser's error kept inside.
            throw new ArgumentException("The workflow is not valid JSON.", nameof(workflowJson), ex);
        }

        // Parse returns null for the literal "null", so this one check covers null, arrays, and scalar roots.
        if (root is not JsonObject workflow)
        {
            throw new ArgumentException("The workflow is not a JSON object of node ids to nodes.", nameof(workflowJson));
        }

        if (!workflow.TryGetPropertyValue(nodeId, out JsonNode? node))
        {
            throw new ArgumentException($"The workflow has no node \"{nodeId}\".", nameof(workflowJson));
        }

        // A node that is not an object, a node with no "inputs", and an "inputs" that is null or not an object all mean
        // the same thing to the caller: there is no input map to change.
        if (node is not JsonObject nodeObject
            || !nodeObject.TryGetPropertyValue("inputs", out JsonNode? inputsNode)
            || inputsNode is not JsonObject inputs)
        {
            throw new ArgumentException($"Node \"{nodeId}\" has no \"inputs\" object.", nameof(workflowJson));
        }

        // TryGetPropertyValue tells "absent" apart from "present with a JSON null value" (true, with a null node), so the
        // two cases get different messages.
        if (!inputs.TryGetPropertyValue(inputName, out JsonNode? input))
        {
            throw new ArgumentException($"Node \"{nodeId}\" has no input \"{inputName}\".", nameof(workflowJson));
        }

        if (input is null || input.GetValueKind() != JsonValueKind.Number)
        {
            throw new ArgumentException($"Input \"{inputName}\" of node \"{nodeId}\" is not a number literal.", nameof(workflowJson));
        }

        // Any number is replaced, a fraction included: the rule is "a number literal is there", not "a valid seed is there".
        inputs[inputName] = JsonValue.Create(seed);
        return workflow.ToJsonString();
    }
}
