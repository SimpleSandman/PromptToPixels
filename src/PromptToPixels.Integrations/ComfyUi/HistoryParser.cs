using System.Text.Json;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Parses the JSON body of ComfyUI's GET /history/{prompt_id} into a <see cref="HistoryEntry"/>.
/// </summary>
/// <remarks>
/// The parser takes a string and does no HTTP, so it can be tested against saved fixtures. ComfyUI answers with an
/// empty object until the job has finished, and then with an object holding one entry keyed by the prompt id. So
/// "no entry" is a normal answer (null), while an entry that is there but broken throws <see cref="FormatException"/>
/// naming the JSON path. Fields not read here (the echoed <c>prompt</c>, <c>status.messages</c>, <c>meta</c>, and
/// image <c>metadata</c>) are ignored, so extra fields in newer ComfyUI versions don't break it.
/// </remarks>
public static class HistoryParser
{
    // The start of every error message, so a log line says which response was broken.
    private const string Source = "ComfyUI /history response";

    /// <summary>Reads the entry for <paramref name="promptId"/> from a /history response.</summary>
    /// <returns>The entry, or null when the response has no property named <paramref name="promptId"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="promptId"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="promptId"/> is empty.</exception>
    /// <exception cref="FormatException">The JSON is invalid, the root is not an object, or the entry is missing a required field or has one of the wrong type.</exception>
    public static HistoryEntry? Parse(string json, string promptId)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrEmpty(promptId);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"{Source} is not valid JSON.", ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} is not a JSON object.");
            }

            // No entry yet: the job is still queued or running. The caller decides whether to keep waiting.
            if (!root.TryGetProperty(promptId, out JsonElement entry))
            {
                return null;
            }

            // Paths start at the prompt id, because that is the property the entry sits under.
            if (entry.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} field \"{promptId}\" is not an object.");
            }

            string statusPath = promptId + ".status";
            if (!entry.TryGetProperty("status", out JsonElement status) || status.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} field \"{statusPath}\" is missing or is not an object.");
            }

            bool completed = GetRequiredBoolean(status, "completed", statusPath + ".completed");
            string statusText = GetRequiredString(status, "status_str", statusPath + ".status_str");

            string outputsPath = promptId + ".outputs";
            if (!entry.TryGetProperty("outputs", out JsonElement outputs) || outputs.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} field \"{outputsPath}\" is missing or is not an object.");
            }

            return new HistoryEntry(promptId, completed, statusText, ParseImages(outputs, outputsPath));
        }
    }

    // Collects the images of every output node, in the order of the response. A node with no "images" property (one
    // that outputs text or latents, for example) is skipped. A node that has "images" must hold an array of objects,
    // so a JSON null is a broken response, not "no images".
    private static List<OutputImage> ParseImages(JsonElement outputs, string outputsPath)
    {
        List<OutputImage> images = [];
        foreach (JsonProperty node in outputs.EnumerateObject())
        {
            string nodePath = $"{outputsPath}.{node.Name}";
            if (node.Value.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{Source} field \"{nodePath}\" is not an object.");
            }

            if (!node.Value.TryGetProperty("images", out JsonElement nodeImages))
            {
                continue;
            }

            if (nodeImages.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException($"{Source} field \"{nodePath}.images\" is not an array.");
            }

            int index = 0;
            foreach (JsonElement image in nodeImages.EnumerateArray())
            {
                string imagePath = $"{nodePath}.images[{index}]";
                if (image.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException($"{Source} field \"{imagePath}\" is not an object.");
                }

                images.Add(new OutputImage(
                    node.Name,
                    GetRequiredString(image, "filename", imagePath + ".filename"),
                    GetRequiredString(image, "subfolder", imagePath + ".subfolder"),
                    GetRequiredString(image, "type", imagePath + ".type")));
                index++;
            }
        }

        return images;
    }

    // A required JSON boolean. The string "true" or the number 1 throws: a status in an unexpected shape should fail
    // loudly, not be guessed at.
    private static bool GetRequiredBoolean(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value)
            || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
        {
            throw new FormatException($"{Source} field \"{path}\" is missing or is not a boolean.");
        }

        return value.GetBoolean();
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
}
