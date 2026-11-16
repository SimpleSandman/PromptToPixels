using System.Text.Json;

namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// Parses what <c>lms ps --json</c> prints to standard output into a list of <see cref="LoadedModel"/>.
/// </summary>
/// <remarks>
/// The parser takes a string and starts no process, so it is tested against the two captured outputs. The capture
/// printed a JSON array: <c>[]</c> with nothing loaded, and an array holding one object when one model was loaded.
/// Anything it can't use throws <see cref="FormatException"/> naming the JSON path, such as <c>[0].sizeBytes</c>. Fields not read here
/// (the model's path, quantization, variants, and the rest) are ignored, so extra fields don't break it.
/// </remarks>
public static class LmsPsParser
{
    // The start of every error message, so a log line says which output was broken.
    private const string Source = "lms ps --json output";

    /// <summary>Parses the standard output of <c>lms ps --json</c>.</summary>
    /// <param name="json">The text the command printed.</param>
    /// <returns>One entry per loaded model, in the order of the output. Empty when nothing is loaded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <exception cref="FormatException">The text is not valid JSON (an empty string included), the root is not an array, an element is not an object, or a required field is missing, has the wrong type, or is negative.</exception>
    public static IReadOnlyList<LoadedModel> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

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
            if (root.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException($"{Source} is not a JSON array.");
            }

            List<LoadedModel> models = [];
            int index = 0;
            foreach (JsonElement entry in root.EnumerateArray())
            {
                // Paths start at the element's index, because the root is an unnamed array.
                string path = $"[{index}]";
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException($"{Source} field \"{path}\" is not an object.");
                }

                models.Add(new LoadedModel(
                    GetRequiredString(entry, "identifier", path + ".identifier"),
                    GetRequiredString(entry, "modelKey", path + ".modelKey"),
                    GetRequiredString(entry, "status", path + ".status"),
                    GetRequiredCount(entry, "contextLength", path + ".contextLength"),
                    GetRequiredCount(entry, "sizeBytes", path + ".sizeBytes")));
                index++;
            }

            return models;
        }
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

    // A required count: a whole number from 0 to long.MaxValue. A fractional, out-of-range, or quoted number throws
    // instead of being truncated or converted. A negative one throws too, because neither a context length nor a size
    // can be below zero, so it can only come from broken output. Zero is allowed.
    private static long GetRequiredCount(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt64(out long number))
        {
            throw new FormatException($"{Source} field \"{path}\" is missing or is not a whole number.");
        }

        if (number < 0)
        {
            throw new FormatException($"{Source} field \"{path}\" is negative.");
        }

        return number;
    }
}
