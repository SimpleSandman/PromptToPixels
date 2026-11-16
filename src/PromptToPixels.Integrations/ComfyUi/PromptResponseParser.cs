using System.Text.Json;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Parses the JSON bodies ComfyUI's POST /prompt returns: the HTTP 200 body that accepts a workflow and the HTTP 400
/// body that rejects it.
/// </summary>
/// <remarks>
/// The parser takes a string and does no HTTP, so it can be tested against saved fixtures. Any response it can't use
/// throws <see cref="FormatException"/> with a message naming the JSON path, so a broken response fails at the call
/// that read it. Fields not listed in the method docs (such as <c>number</c> or <c>extra_info</c>) are ignored, so
/// extra fields in newer ComfyUI versions don't break it.
/// </remarks>
public static class PromptResponseParser
{
    // The start of every error message, so a log line says which response was broken.
    private const string Source = "ComfyUI /prompt response";

    /// <summary>Reads the prompt id from an accepted (HTTP 200) /prompt response.</summary>
    /// <returns>The <c>prompt_id</c> value, used to look the job up in /history.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <exception cref="FormatException">The JSON is invalid, the root is not an object, or <c>prompt_id</c> is missing, empty, or not a string.</exception>
    public static string ParseAccepted(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using JsonDocument document = ParseDocument(json);
        JsonElement root = GetRootObject(document);

        // An empty id is rejected too: it can't be looked up in /history, so accepting it would only move the
        // failure to a later, less obvious place.
        if (!root.TryGetProperty("prompt_id", out JsonElement promptId)
            || promptId.ValueKind != JsonValueKind.String
            || promptId.GetString() is not { Length: > 0 } id)
        {
            throw new FormatException($"{Source} field \"prompt_id\" is missing, empty, or not a string.");
        }

        return id;
    }

    /// <summary>Reads why ComfyUI rejected a workflow from a rejected (HTTP 400) /prompt response.</summary>
    /// <remarks>
    /// <c>node_errors</c> may be missing, which means no node errors. Each node error becomes one line,
    /// <c>{nodeId} ({class_type}): {message}</c>, followed by <c>: {details}</c> when <c>details</c> is a non-empty
    /// string. The lines keep the order of the response.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <exception cref="FormatException">The JSON is invalid, the root is not an object, or a required field is missing or has the wrong type.</exception>
    public static PromptRejection ParseRejection(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using JsonDocument document = ParseDocument(json);
        JsonElement root = GetRootObject(document);

        if (!root.TryGetProperty("error", out JsonElement error) || error.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{Source} field \"error\" is missing or is not an object.");
        }

        string errorType = GetRequiredString(error, "type", "error.type");
        string message = GetRequiredString(error, "message", "error.message");

        return new PromptRejection(errorType, message, ParseNodeErrors(root));
    }

    // Turns "node_errors" into one text line per error. A missing property means ComfyUI named no node (the
    // missing_node_type capture sends an empty object instead, which gives the same empty list). A property that is
    // present must be an object, so a JSON null is a broken response, not "no errors".
    private static List<string> ParseNodeErrors(JsonElement root)
    {
        List<string> lines = [];
        if (!root.TryGetProperty("node_errors", out JsonElement nodeErrors))
        {
            return lines;
        }

        if (nodeErrors.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{Source} field \"node_errors\" is not an object.");
        }

        // EnumerateObject keeps document order, so the lines come out in the order ComfyUI sent them.
        foreach (JsonProperty node in nodeErrors.EnumerateObject())
        {
            string nodePath = $"node_errors.{node.Name}";
            if (node.Value.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} field \"{nodePath}\" is not an object.");
            }

            string classType = GetRequiredString(node.Value, "class_type", nodePath + ".class_type");

            if (!node.Value.TryGetProperty("errors", out JsonElement errors) || errors.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException($"{Source} field \"{nodePath}.errors\" is missing or is not an array.");
            }

            int index = 0;
            foreach (JsonElement item in errors.EnumerateArray())
            {
                string itemPath = $"{nodePath}.errors[{index}]";
                if (item.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException($"{Source} field \"{itemPath}\" is not an object.");
                }

                string itemMessage = GetRequiredString(item, "message", itemPath + ".message");
                string? details = GetOptionalString(item, "details", itemPath + ".details");

                // ComfyUI sends "details": "" when it has nothing to add, so an empty string gets no suffix either.
                string line = $"{node.Name} ({classType}): {itemMessage}";
                lines.Add(string.IsNullOrEmpty(details) ? line : $"{line}: {details}");
                index++;
            }
        }

        return lines;
    }

    // Parses the text, turning a JsonException into a FormatException so callers handle one exception type for any
    // response they can't use. The JsonException stays as InnerException for the position of the error.
    private static JsonDocument ParseDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"{Source} is not valid JSON.", ex);
        }
    }

    // Both response shapes are objects. Without this check, TryGetProperty would throw InvalidOperationException on an
    // array or a literal, which would escape as the wrong exception type.
    private static JsonElement GetRootObject(JsonDocument document)
    {
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{Source} is not a JSON object.");
        }

        return root;
    }

    // A required string field. Missing, null, or non-string throws, naming the JSON path.
    private static string GetRequiredString(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"{Source} field \"{path}\" is missing or is not a string.");
        }

        return value.GetString()!;
    }

    // An optional string field: missing returns null. A value that is present must be a string, so a JSON null or a
    // number throws, naming the JSON path, rather than being silently dropped.
    private static string? GetOptionalString(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"{Source} field \"{path}\" is not a string.");
        }

        return value.GetString();
    }
}
