using System.Globalization;
using System.Text;

using PromptToPixels.Harness.Measurements;

using Xunit;

namespace PromptToPixels.Harness.Tests.Measurements;

/// <summary>
/// Tests the exact bytes CsvMeasurementWriter produces: header, field formatting, RFC 4180 quoting,
/// line endings, culture independence, and encoding.
/// </summary>
/// <remarks>
/// Interview angle: CSV looks trivial until a German locale writes "5,500" into a comma-separated file,
/// a note contains a newline, or a BOM turns the first column name into "﻿run_id". Each test here
/// pins down one of those classic failures, mostly by comparing exact strings or bytes rather than "looks right".
/// </remarks>
public class CsvMeasurementWriterTests
{
    private const string Crlf = "\r\n";

    // The formatted line for SampleRow(). Values were picked so every column has an easy-to-check value:
    // 5.5 GB, 0.5 GB, 16 GB, 4 GB, 1234.5 ms (which has a decimal point).
    private const string SampleRowCsv = "run-001,3,after_free,2026-11-11T21:55:30.123Z,5.500,0.500,16.000,4.000,1234.5,ok";

    // A fully populated row with readable values. Tests use `with` to change only the field they care about.
    private static MeasurementRow SampleRow()
    {
        return new MeasurementRow(
            RunId: "run-001",
            Iteration: 3,
            StepName: "after_free",
            TimestampUtc: new DateTimeOffset(2026, 11, 11, 21, 55, 30, 123, TimeSpan.Zero),
            DedicatedVramBytes: 5_905_580_032L,
            SharedVramBytes: 536_870_912L,
            SystemRamBytes: 17_179_869_184L,
            ComfyUiFreeVramBytes: 4_294_967_296L,
            Elapsed: TimeSpan.FromTicks(12_345_000L),
            Notes: "ok");
    }

    // Writes rows through the TextWriter overload and returns the text.
    private static string WriteToString(params MeasurementRow[] rows)
    {
        using StringWriter writer = new(CultureInfo.InvariantCulture);
        CsvMeasurementWriter.Write(writer, rows);
        return writer.ToString();
    }

    // Proves the header is exactly the documented column list, so downstream scripts can rely on the names.
    [Fact]
    public void Write_NoRows_WritesOnlyHeaderLine()
    {
        Assert.Equal(
            "run_id,iteration,step,timestamp_utc,dedicated_vram_gb,shared_vram_gb,system_ram_gb,comfyui_free_vram_gb,elapsed_ms,notes" + Crlf,
            WriteToString());
    }

    // Proves every column is formatted as documented: GB to three decimals, ISO-8601 UTC timestamp, and elapsed ms.
    [Fact]
    public void FormatRow_FullRow_MatchesExpectedLine()
    {
        Assert.Equal(SampleRowCsv, CsvMeasurementWriter.FormatRow(SampleRow()));
    }

    // Proves null readings become empty fields, not "0" or "null", so missing data stays distinguishable from zero.
    [Fact]
    public void FormatRow_NullOptionalValues_WritesEmptyFields()
    {
        MeasurementRow row = SampleRow() with { ComfyUiFreeVramBytes = null, Elapsed = null };

        Assert.Equal(
            "run-001,3,after_free,2026-11-11T21:55:30.123Z,5.500,0.500,16.000,,,ok",
            CsvMeasurementWriter.FormatRow(row));
    }

    // Proves RFC 4180 quoting: a field with a comma, quote, CR, or LF is wrapped in quotes and inner quotes are doubled.
    // Plain fields are left unquoted. Notes is the last column, so the line must end with the escaped value.
    [Theory]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("line1\nline2", "\"line1\nline2\"")]
    [InlineData("line1\r\nline2", "\"line1\r\nline2\"")]
    [InlineData("cr\ronly", "\"cr\ronly\"")]
    [InlineData("plain text", "plain text")]
    [InlineData("", "")]
    public void FormatRow_Notes_AppliesRfc4180Quoting(string notes, string expectedField)
    {
        string line = CsvMeasurementWriter.FormatRow(SampleRow() with { Notes = notes });

        Assert.Equal("run-001,3,after_free,2026-11-11T21:55:30.123Z,5.500,0.500,16.000,4.000,1234.5," + expectedField, line);
    }

    // Proves quoting applies to every text column, not only notes. A comma in the run id or step name would otherwise shift columns.
    [Fact]
    public void FormatRow_CommaInRunIdAndStep_QuotesThoseFields()
    {
        MeasurementRow row = SampleRow() with { RunId = "run,1", StepName = "load,warm" };

        Assert.StartsWith("\"run,1\",3,\"load,warm\",", CsvMeasurementWriter.FormatRow(row));
    }

    // Proves each record, including the header, ends with CRLF as RFC 4180 requires, whatever OS the harness runs on.
    [Fact]
    public void Write_MultipleRows_EachLineEndsWithCrlf()
    {
        MeasurementRow second = SampleRow() with { Iteration = 4 };

        string expected =
            CsvMeasurementWriter.Header + Crlf
            + SampleRowCsv + Crlf
            + SampleRowCsv.Replace("run-001,3,", "run-001,4,") + Crlf;

        Assert.Equal(expected, WriteToString(SampleRow(), second));
    }

    // Proves a timestamp with a non-UTC offset is converted to UTC. 22:55 at +01:00 is 21:55Z. Without this, rows from
    // different time zones would sort wrongly.
    [Fact]
    public void FormatRow_NonUtcOffset_NormalizesToUtc()
    {
        MeasurementRow row = SampleRow() with
        {
            TimestampUtc = new DateTimeOffset(2026, 11, 11, 22, 55, 30, 123, TimeSpan.FromHours(1)),
        };

        Assert.Contains(",2026-11-11T21:55:30.123Z,", CsvMeasurementWriter.FormatRow(row));
    }

    // Proves the output doesn't depend on the thread culture. Under de-DE, "5.500" or "1234.5" written as "5,500" or
    // "1234,5" would add extra columns. The exact same line must come out.
    [Fact]
    public void Write_UnderGermanCulture_KeepsDotDecimals()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");

            using StringWriter writer = new(CultureInfo.CurrentCulture);
            CsvMeasurementWriter.Write(writer, [SampleRow()]);

            Assert.Equal(CsvMeasurementWriter.Header + Crlf + SampleRowCsv + Crlf, writer.ToString());
        }
        finally
        {
            // Restore the culture so de-DE doesn't leak into other tests on this thread.
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    // Proves stream output is UTF-8 without a BOM. The first bytes must be "run_id", not EF BB BF, and a
    // non-ASCII note ("é") must be encoded as UTF-8 (C3 A9), not as a single-byte code page.
    [Fact]
    public void Write_ToStream_IsUtf8WithoutBom()
    {
        using MemoryStream stream = new();

        CsvMeasurementWriter.Write(stream, [SampleRow() with { Notes = "café" }]);
        byte[] bytes = stream.ToArray();

        Assert.Equal("run_id"u8.ToArray(), bytes[..6]);
        Assert.Equal(
            CsvMeasurementWriter.Header + Crlf + SampleRowCsv.Replace(",ok", ",café") + Crlf,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytes));
        // "caf" + é as the two UTF-8 bytes C3 A9 + CRLF. A Latin-1 writer would give a single E9 byte instead.
        Assert.Equal(new byte[] { 0x63, 0x61, 0x66, 0xC3, 0xA9, 0x0D, 0x0A }, bytes[^7..]);
    }

    // Proves the writer leaves the caller's stream open. The harness may write more to it or dispose it itself.
    [Fact]
    public void Write_ToStream_LeavesStreamOpen()
    {
        using MemoryStream stream = new();

        CsvMeasurementWriter.Write(stream, [SampleRow()]);

        Assert.True(stream.CanWrite);
    }
}