using System.Globalization;
using System.Text;

using PromptToPixels.Integrations.Units;

namespace PromptToPixels.Harness.Measurements;

/// <summary>
/// Writes <see cref="MeasurementRow"/>s as CSV: a header line, then one line per row.
/// </summary>
/// <remarks>
/// The output has to open identically in Excel, pandas, or a diff on any machine, so:
/// <list type="bullet">
/// <item>Numbers and dates use the invariant culture. A de-DE machine still writes "5.500", not "5,500",
/// which would split a column in two.</item>
/// <item>Quoting follows RFC 4180. A field is quoted only if it contains a comma, double quote, CR, or LF,
/// and inner quotes are doubled. Every line ends with CRLF.</item>
/// <item>Stream output is UTF-8 without a BOM, so the first header column reads "run_id", not U+FEFF + "run_id".
/// Without a BOM, plain ASCII opens the same everywhere, but non-ASCII text may be misread by a spreadsheet app
/// that opens the file directly. Notes are ASCII in practice.</item>
/// </list>
/// The writer does no file I/O. The caller owns the stream or writer.
/// </remarks>
public static class CsvMeasurementWriter
{
    /// <summary>The header line, in the column order of <see cref="FormatRow"/>.</summary>
    public const string Header =
        "run_id,iteration,step,timestamp_utc,dedicated_vram_gb,shared_vram_gb,system_ram_gb,comfyui_free_vram_gb,elapsed_ms,notes";

    // RFC 4180 line terminator. It is written explicitly instead of using TextWriter.NewLine, so output is the same on every OS.
    private const string LineTerminator = "\r\n";

    // UTF-8 with the BOM disabled. Encoding.UTF8 would write EF BB BF at the start of the stream.
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    // Characters that force a field to be quoted under RFC 4180.
    private static readonly char[] CharactersRequiringQuotes = [',', '"', '\r', '\n'];

    /// <summary>
    /// Writes the header and rows to <paramref name="stream"/> as UTF-8 without a BOM. The stream is left open.
    /// </summary>
    public static void Write(Stream stream, IEnumerable<MeasurementRow> rows)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(rows);

        // leaveOpen: the caller created the stream, so the caller disposes it.
        using StreamWriter writer = new(stream, Utf8NoBom, bufferSize: 4096, leaveOpen: true);
        Write(writer, rows);
    }

    /// <summary>
    /// Writes the header and rows to <paramref name="writer"/>. The writer's encoding decides the bytes.
    /// </summary>
    public static void Write(TextWriter writer, IEnumerable<MeasurementRow> rows)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(rows);

        writer.Write(Header);
        writer.Write(LineTerminator);
        foreach (MeasurementRow row in rows)
        {
            writer.Write(FormatRow(row));
            writer.Write(LineTerminator);
        }

        writer.Flush();
    }

    /// <summary>
    /// Formats one row as a CSV line, without the line terminator.
    /// </summary>
    /// <remarks>
    /// GB columns use three decimals. The timestamp is converted to UTC and written as
    /// yyyy-MM-ddTHH:mm:ss.fffZ. elapsed_ms has up to three decimals. A null value becomes an empty field.
    /// </remarks>
    public static string FormatRow(MeasurementRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        CultureInfo invariant = CultureInfo.InvariantCulture;
        string[] fields =
        [
            Escape(row.RunId),
            row.Iteration.ToString(invariant),
            Escape(row.StepName),
            row.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", invariant),
            ByteUnits.FormatGb(row.DedicatedVramBytes),
            ByteUnits.FormatGb(row.SharedVramBytes),
            ByteUnits.FormatGb(row.SystemRamBytes),
            row.ComfyUiFreeVramBytes is long freeBytes ? ByteUnits.FormatGb(freeBytes) : string.Empty,
            row.Elapsed is TimeSpan elapsed ? elapsed.TotalMilliseconds.ToString("0.###", invariant) : string.Empty,
            Escape(row.Notes),
        ];

        return string.Join(',', fields);
    }

    /// <summary>
    /// Applies RFC 4180 quoting to a text field. Null becomes empty, and plain text is returned unchanged.
    /// </summary>
    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.IndexOfAny(CharactersRequiringQuotes) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}