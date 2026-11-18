using System.Globalization;
using System.Text;
using System.Text.Json;

using PromptToPixels.Harness.Thresholds;

namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// Writes a <see cref="RunSummary"/> as indented JSON with a fixed layout: four objects (run, stack, thresholds, result)
/// with fixed property names in a fixed order.
/// </summary>
/// <remarks>
/// The file has to read and diff the same on every machine, so:
/// <list type="bullet">
/// <item>Two-space indentation and "\n" line ends on every OS, with one "\n" after the closing brace.</item>
/// <item><c>started_utc</c> is UTC, yyyy-MM-ddTHH:mm:ss.fffZ, truncated to the millisecond like the CSV timestamps.</item>
/// <item>Byte limits are whole numbers. Time limits are milliseconds, with a fraction only when there is one.</item>
/// <item>Text goes through <see cref="Utf8JsonWriter"/>'s default encoder, which allows only the Basic Latin range and
/// escapes HTML-sensitive characters and "+". Every byte of the output is ASCII, and a JSON parser reads each value back
/// as the original text.</item>
/// <item>No value depends on the thread culture, and stream output is UTF-8 without a BOM.</item>
/// </list>
/// The writer does no file I/O. <see cref="RoundTrip.RunFileWriter"/> puts the output in a file.
/// </remarks>
public static class RunSummaryWriter
{
    // Indented with two spaces and "\n", whatever Environment.NewLine is on the machine. No Encoder is set, so the
    // writer uses its default one.
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
    };

    /// <summary>Returns the summary as JSON text, ending with one "\n".</summary>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="RunSummary.RunId"/>, <see cref="RunSummary.Stack"/>, <see cref="RunSummary.Thresholds"/>, or
    /// <see cref="RunSummary.Violations"/> is null. <see cref="ArgumentException.ParamName"/> is "summary".
    /// </exception>
    public static string Format(RunSummary summary)
    {
        // The output is ASCII (see the remarks), so decoding the UTF-8 bytes gives the same characters one for one.
        return Encoding.UTF8.GetString(ToUtf8Bytes(summary));
    }

    /// <summary>
    /// Writes the same bytes <see cref="Format"/> returns, as UTF-8 without a BOM, to <paramref name="stream"/>. The stream
    /// is left open.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="ArgumentException">A field <see cref="Format"/> needs is null. Nothing is written to the stream.</exception>
    public static void Write(Stream stream, RunSummary summary)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // Built in full before the first byte reaches the stream, so a bad summary leaves the stream untouched.
        byte[] bytes = ToUtf8Bytes(summary);

        // The caller created the stream, so the caller disposes it.
        stream.Write(bytes);
        stream.Flush();
    }

    // Checks the summary, then writes it with Utf8JsonWriter into memory and appends the final "\n". Format and Write both
    // use these bytes, so they can't drift apart.
    private static byte[] ToUtf8Bytes(RunSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        RequireNotNull(summary.RunId, nameof(RunSummary.RunId));
        RequireNotNull(summary.Stack, nameof(RunSummary.Stack));
        RequireNotNull(summary.Thresholds, nameof(RunSummary.Thresholds));
        RequireNotNull(summary.Violations, nameof(RunSummary.Violations));

        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer, WriterOptions))
        {
            writer.WriteStartObject();

            writer.WriteStartObject("run");
            writer.WriteString("run_id", summary.RunId);
            // Same pattern and culture as the CSV timestamp column. "fff" truncates, so the time is never rounded into
            // the next second.
            writer.WriteString(
                "started_utc",
                summary.StartedUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            writer.WriteBoolean("forced_failure", summary.ForcedFailure);
            writer.WriteEndObject();

            RunMetadata stack = summary.Stack;
            writer.WriteStartObject("stack");
            writer.WriteString("driver_version", stack.DriverVersion);
            writer.WriteString("comfyui_version", stack.ComfyUiVersion);
            writer.WriteString("pytorch_version", stack.PyTorchVersion);
            writer.WriteString("llm_runtime", stack.LlmRuntime);
            writer.WriteString("llm_runtime_version", stack.LlmRuntimeVersion);
            writer.WriteString("model_key", stack.ModelKey);
            writer.WriteNumber("context_length", stack.ContextLength);
            writer.WriteEndObject();

            // Bytes as whole numbers, exactly as the evaluator compares them. Times as milliseconds, a double, so a limit
            // that is not a whole number of milliseconds keeps its fraction.
            HarnessThresholds thresholds = summary.Thresholds;
            writer.WriteStartObject("thresholds");
            writer.WriteNumber("max_dedicated_after_free_bytes", thresholds.MaxDedicatedAfterFreeBytes);
            writer.WriteNumber("max_dedicated_with_llm_bytes", thresholds.MaxDedicatedWithLlmBytes);
            writer.WriteNumber("max_shared_growth_on_llm_load_bytes", thresholds.MaxSharedGrowthOnLlmLoadBytes);
            writer.WriteNumber("max_eject_above_free_bytes", thresholds.MaxEjectAboveFreeBytes);
            writer.WriteNumber("max_llm_load_time_ms", thresholds.MaxLlmLoadTime.TotalMilliseconds);
            writer.WriteNumber("max_warm_generation_time_ms", thresholds.MaxWarmGenerationTime.TotalMilliseconds);
            writer.WriteEndObject();

            writer.WriteStartObject("result");
            writer.WriteBoolean("passed", summary.Passed);
            writer.WriteStartArray("violations");
            foreach (string violation in summary.Violations)
            {
                writer.WriteStringValue(violation);
            }

            writer.WriteEndArray();
            writer.WriteBoolean("llm_load_skipped", summary.LlmLoadSkipped);
            // WriteString with a null value writes JSON null, so a missing error type reads as null, not "".
            writer.WriteString("error_type", summary.ErrorType);
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        // The writer adds no line end after the last brace, so the one "\n" the format requires is added here.
        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    // A required field that is null names the record and the property, with "summary" as the parameter.
    private static void RequireNotNull(object? value, string propertyName)
    {
        if (value is null)
        {
            throw new ArgumentException($"RunSummary.{propertyName} is null.", "summary");
        }
    }
}
