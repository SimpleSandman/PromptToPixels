using System.Text.Json;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Parses the JSON body of ComfyUI's GET /system_stats into <see cref="SystemStats"/>.
/// </summary>
/// <remarks>
/// The parser takes a string and does no HTTP, so it can be tested against a saved fixture.
/// Any response it can't use throws <see cref="FormatException"/> with a message naming the problem field.
/// A harness run with no GPU device or no version info would produce meaningless results, so it fails at the start.
/// Fields the harness doesn't use (os, RAM, torch_vram_*) are ignored, so extra fields in newer ComfyUI versions don't break it.
/// </remarks>
public static class SystemStatsParser
{
    /// <summary>Parses a /system_stats response body.</summary>
    /// <exception cref="FormatException">The JSON is invalid, a required field is missing or has the wrong type, a byte count is negative, or there are no devices.</exception>
    public static SystemStats Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException("ComfyUI /system_stats response is not valid JSON.", ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("ComfyUI /system_stats response is not a JSON object.");
            }

            if (!root.TryGetProperty("system", out JsonElement system) || system.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("ComfyUI /system_stats response is missing the \"system\" object.");
            }

            string comfyUiVersion = GetRequiredString(system, "comfyui_version", "system.comfyui_version");
            string pyTorchVersion = GetRequiredString(system, "pytorch_version", "system.pytorch_version");

            return new SystemStats(comfyUiVersion, pyTorchVersion, ParseDevices(root));
        }
    }

    // Reads the "devices" array. Missing, null, and empty all mean the same thing to the harness: no GPU to measure.
    private static List<GpuDevice> ParseDevices(JsonElement root)
    {
        bool hasDevices = root.TryGetProperty("devices", out JsonElement devices)
            && devices.ValueKind != JsonValueKind.Null;

        if (hasDevices && devices.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("ComfyUI /system_stats field \"devices\" is not an array.");
        }

        if (!hasDevices || devices.GetArrayLength() == 0)
        {
            throw new FormatException(
                "ComfyUI /system_stats response contains no devices. Expected at least one entry in \"devices\"; is ComfyUI running on the GPU?");
        }

        List<GpuDevice> result = [];
        int index = 0;
        foreach (JsonElement device in devices.EnumerateArray())
        {
            string path = $"devices[{index}]";
            if (device.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"ComfyUI /system_stats field \"{path}\" is not an object.");
            }

            result.Add(new GpuDevice(
                GetRequiredString(device, "name", path + ".name"),
                GetRequiredByteCount(device, "vram_total", path + ".vram_total"),
                GetRequiredByteCount(device, "vram_free", path + ".vram_free")));
            index++;
        }

        return result;
    }

    // A required string field. Missing, null, or non-string throws, naming the JSON path.
    private static string GetRequiredString(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"ComfyUI /system_stats field \"{path}\" is missing or is not a string.");
        }

        return value.GetString()!;
    }

    // A required byte count: a whole number from 0 to long.MaxValue. A fractional or out-of-range number throws instead
    // of being truncated. A negative one throws too, because no amount of memory is below zero, so it can only come
    // from a broken response. Zero is allowed. Every byte count the parser reads goes through here, so none can skip the check.
    private static long GetRequiredByteCount(JsonElement parent, string property, string path)
    {
        if (!parent.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt64(out long number))
        {
            throw new FormatException($"ComfyUI /system_stats field \"{path}\" is missing or is not a whole number of bytes.");
        }

        if (number < 0)
        {
            throw new FormatException($"ComfyUI /system_stats field \"{path}\" is a negative number of bytes.");
        }

        return number;
    }
}