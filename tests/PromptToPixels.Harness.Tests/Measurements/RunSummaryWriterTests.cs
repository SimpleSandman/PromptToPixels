using System.Globalization;
using System.Text;
using System.Text.Json;

using PromptToPixels.Harness.Measurements;
using PromptToPixels.Harness.Thresholds;

using Xunit;

namespace PromptToPixels.Harness.Tests.Measurements;

/// <summary>
/// Tests the exact text RunSummaryWriter produces: layout, property names and order, number and time formats, escaping,
/// culture independence, stream output, and the null checks.
/// </summary>
/// <remarks>
/// Interview angle: a file format is an API. Scripts and diffs will read this JSON, so the tests compare whole texts
/// against a sample written out by hand, and each variation changes exactly one line of that sample. A test that only
/// parsed the output would miss a changed indent, a CRLF on Windows, a missing final newline, or a property moved to
/// another place, all of which make two runs' summaries diff badly.
/// </remarks>
public class RunSummaryWriterTests
{
    // The fixed sample text, as the writer must produce it. The literal's own line ends depend on how git checked this
    // file out (LF or CRLF), so they are normalized to "\n" here. That changes only the test source, not what is compared:
    // the writer must still produce "\n" line ends and the one final "\n".
    private static readonly string SampleText = """
        {
          "run": {
            "run_id": "20261117T153012Z",
            "started_utc": "2026-11-17T15:30:12.345Z",
            "forced_failure": false
          },
          "stack": {
            "driver_version": "driver 1.2.3",
            "comfyui_version": "0.44.2",
            "pytorch_version": "2.12.0",
            "llm_runtime": "llama.cpp-win-x86_64-vulkan-avx2",
            "llm_runtime_version": "2.71.0",
            "model_key": "qwen/qwen3.5-9b",
            "context_length": 8192
          },
          "thresholds": {
            "max_dedicated_after_free_bytes": 5905580032,
            "max_dedicated_with_llm_bytes": 13421772800,
            "max_shared_growth_on_llm_load_bytes": 536870912,
            "max_eject_above_free_bytes": 536870912,
            "max_llm_load_time_ms": 8000,
            "max_warm_generation_time_ms": 22000
          },
          "result": {
            "passed": true,
            "violations": [],
            "llm_load_skipped": false,
            "error_type": null
          }
        }
        """.ReplaceLineEndings("\n") + "\n";

    // The fixed sample summary. Tests use `with` to change one field.
    private static RunSummary Sample()
    {
        return new RunSummary(
            RunId: "20261117T153012Z",
            StartedUtc: new DateTimeOffset(2026, 11, 17, 15, 30, 12, 345, TimeSpan.Zero),
            ForcedFailure: false,
            Stack: new RunMetadata(
                DriverVersion: "driver 1.2.3",
                ComfyUiVersion: "0.44.2",
                PyTorchVersion: "2.12.0",
                LlmRuntime: "llama.cpp-win-x86_64-vulkan-avx2",
                LlmRuntimeVersion: "2.71.0",
                ModelKey: "qwen/qwen3.5-9b",
                ContextLength: 8192),
            Thresholds: HarnessThresholds.Default,
            Passed: true,
            Violations: [],
            LlmLoadSkipped: false,
            ErrorType: null);
    }

    // The sample text with one line changed. It fails the test if the old text is not found exactly once, so a typo in a
    // test can't make the expected text equal the unchanged sample and pass by accident.
    private static string SampleTextWith(string oldText, string newText)
    {
        int first = SampleText.IndexOf(oldText, StringComparison.Ordinal);
        Assert.True(first >= 0, $"The sample does not contain {oldText}.");
        Assert.True(SampleText.IndexOf(oldText, first + 1, StringComparison.Ordinal) < 0, $"The sample contains {oldText} more than once.");
        return SampleText.Replace(oldText, newText, StringComparison.Ordinal);
    }

    // A JSON escape: a backslash, "u", and the given four hex digits. Built from pieces so this source file never holds
    // a backslash-u sequence that an editor or C# itself could read as the character.
    private static string JsonEscape(string hexDigits)
    {
        return "\\" + "u" + hexDigits;
    }

    // Checks an ArgumentException naming "summary" whose message starts with the expected text.
    private static void AssertSummaryError(RunSummary summary, string expectedMessage)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>("summary", () => RunSummaryWriter.Format(summary));
        Assert.StartsWith(expectedMessage, ex.Message);
    }

    // Proves the writer's output for the fixed sample matches the expected text character for character: names, order,
    // two-space indents, "\n" line ends, number formats, the empty array, null, and the final "\n".
    [Fact]
    public void Format_Sample_MatchesExpectedText()
    {
        Assert.Equal(SampleText, RunSummaryWriter.Format(Sample()));
    }

    // Proves violations are written as strings in the order given, not sorted.
    [Fact]
    public void Format_Violations_KeepOrder()
    {
        RunSummary summary = Sample() with { Passed = false, Violations = ["b: second", "a: first", "c: third"] };

        using JsonDocument json = JsonDocument.Parse(RunSummaryWriter.Format(summary));
        string?[] violations = json.RootElement.GetProperty("result").GetProperty("violations")
            .EnumerateArray().Select(violation => violation.GetString()).ToArray();

        Assert.Equal(["b: second", "a: first", "c: third"], violations);
    }

    // Proves forced_failure carries the flag: true changes that one line and nothing else.
    [Fact]
    public void Format_ForcedFailure_True()
    {
        Assert.Equal(
            SampleTextWith("\"forced_failure\": false", "\"forced_failure\": true"),
            RunSummaryWriter.Format(Sample() with { ForcedFailure = true }));
    }

    // Proves llm_load_skipped carries the flag: true changes that one line and nothing else.
    [Fact]
    public void Format_LlmLoadSkipped_True()
    {
        Assert.Equal(
            SampleTextWith("\"llm_load_skipped\": false", "\"llm_load_skipped\": true"),
            RunSummaryWriter.Format(Sample() with { LlmLoadSkipped = true }));
    }

    // Proves an error type is written as a string in place of null.
    [Fact]
    public void Format_ErrorType_Present()
    {
        Assert.Equal(
            SampleTextWith("\"error_type\": null", "\"error_type\": \"TimeoutException\""),
            RunSummaryWriter.Format(Sample() with { ErrorType = "TimeoutException" }));
    }

    // Proves a time limit that is not a whole number of milliseconds keeps its fraction: 1.5 ms (15,000 ticks) is 1.5.
    [Fact]
    public void Format_FractionalMilliseconds()
    {
        RunSummary summary = Sample() with
        {
            Thresholds = HarnessThresholds.Default with { MaxLlmLoadTime = TimeSpan.FromTicks(15_000) },
        };

        Assert.Equal(
            SampleTextWith("\"max_llm_load_time_ms\": 8000", "\"max_llm_load_time_ms\": 1.5"),
            RunSummaryWriter.Format(summary));
    }

    // Proves a start time with an offset is written in UTC: 16:30:12.345 at +01:00 gives the sample's 15:30:12.345Z.
    [Fact]
    public void Format_StartTimeWithOffset_ConvertedToUtc()
    {
        RunSummary summary = Sample() with
        {
            StartedUtc = new DateTimeOffset(2026, 11, 17, 16, 30, 12, 345, TimeSpan.FromHours(1)),
        };

        Assert.Equal(SampleText, RunSummaryWriter.Format(summary));
    }

    // Proves the start time is truncated to the millisecond, never rounded: 9,999 ticks past .345 still gives .345.
    [Fact]
    public void Format_StartTime_TruncatedToMilliseconds()
    {
        RunSummary summary = Sample() with { StartedUtc = Sample().StartedUtc.AddTicks(9_999) };

        Assert.Equal(SampleText, RunSummaryWriter.Format(summary));
    }

    // Proves text with "+" and a non-ASCII letter comes out as pure ASCII and still reads back as the original text. The
    // two escaped forms below were observed in a test run on .NET 10 on 2026-11-17. The exact escape text,
    // including the letter case of the hex digits, is not documented. They are pinned because the default encoder escapes
    // "+" and the relaxed encoder does not, so an escaped "+" shows the relaxed encoder is not in use.
    [Fact]
    public void Format_PlusSignAndNonAsciiText_ReadBackEqual_AndOutputIsAscii()
    {
        RunMetadata stack = Sample().Stack with { DriverVersion = "driver é 1.2.3", PyTorchVersion = "2.12.0+rocm7.14.0" };

        string text = RunSummaryWriter.Format(Sample() with { Stack = stack });

        Assert.True(Ascii.IsValid(text), "The output contains a character outside ASCII.");
        using JsonDocument json = JsonDocument.Parse(text);
        Assert.Equal("driver é 1.2.3", json.RootElement.GetProperty("stack").GetProperty("driver_version").GetString());
        Assert.Equal("2.12.0+rocm7.14.0", json.RootElement.GetProperty("stack").GetProperty("pytorch_version").GetString());
        // GetRawText returns each value's JSON text as written, quotes and escapes included.
        Assert.Equal("\"driver " + JsonEscape("00E9") + " 1.2.3\"", json.RootElement.GetProperty("stack").GetProperty("driver_version").GetRawText());
        Assert.Equal("\"2.12.0" + JsonEscape("002B") + "rocm7.14.0\"", json.RootElement.GetProperty("stack").GetProperty("pytorch_version").GetRawText());
    }

    // Proves the output doesn't depend on the thread culture. The culture is de-DE with its time separator changed to
    // ".", and the sample uses a 1.5 ms limit, so both the ":" in started_utc and the "." in 1.5 would change if the
    // writer used the current culture. The two preconditions show this culture really formats them differently.
    [Fact]
    public void Format_UnderGermanCulture_SameText()
    {
        CultureInfo german = (CultureInfo)new CultureInfo("de-DE").Clone();
        german.DateTimeFormat.TimeSeparator = ".";
        Assert.Equal("15.30", new DateTime(2026, 11, 17, 15, 30, 0).ToString("HH:mm", german));
        Assert.Equal("1,5", 1.5.ToString(german));

        RunSummary summary = Sample() with
        {
            Thresholds = HarnessThresholds.Default with { MaxLlmLoadTime = TimeSpan.FromTicks(15_000) },
        };
        string expected = SampleTextWith("\"max_llm_load_time_ms\": 8000", "\"max_llm_load_time_ms\": 1.5");

        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = german;
            CultureInfo.CurrentUICulture = german;

            Assert.Equal(expected, RunSummaryWriter.Format(summary));
        }
        finally
        {
            // Restore the culture so the modified de-DE doesn't leak into other tests on this thread.
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    // Proves a null summary is an ArgumentNullException naming "summary".
    [Fact]
    public void Format_NullSummary_Throws()
    {
        Assert.Throws<ArgumentNullException>("summary", () => RunSummaryWriter.Format(null!));
    }

    // Proves a null run id is refused with a message naming the property, not written as JSON null.
    [Fact]
    public void Format_NullRunId_Throws()
    {
        AssertSummaryError(Sample() with { RunId = null! }, "RunSummary.RunId is null.");
    }

    // Proves a null stack is refused with a message naming the property, not a NullReferenceException.
    [Fact]
    public void Format_NullStack_Throws()
    {
        AssertSummaryError(Sample() with { Stack = null! }, "RunSummary.Stack is null.");
    }

    // Proves null thresholds are refused with a message naming the property, not a NullReferenceException.
    [Fact]
    public void Format_NullThresholds_Throws()
    {
        AssertSummaryError(Sample() with { Thresholds = null! }, "RunSummary.Thresholds is null.");
    }

    // Proves null violations are refused with a message naming the property, not written as an empty array.
    [Fact]
    public void Format_NullViolations_Throws()
    {
        AssertSummaryError(Sample() with { Violations = null! }, "RunSummary.Violations is null.");
    }

    // Proves stream output has no BOM: the first byte is "{" (0x7B), not EF BB BF.
    [Fact]
    public void Write_NoBom_StartsWithBrace()
    {
        using MemoryStream stream = new();

        RunSummaryWriter.Write(stream, Sample());

        Assert.Equal((byte)'{', stream.ToArray()[0]);
    }

    // Proves the writer leaves the caller's stream open, so the caller decides when to dispose it.
    [Fact]
    public void Write_LeavesStreamOpen()
    {
        using MemoryStream stream = new();

        RunSummaryWriter.Write(stream, Sample());

        Assert.True(stream.CanWrite);
    }

    // Proves Write and Format agree byte for byte: the stream holds exactly Format's text as UTF-8 without a BOM.
    [Fact]
    public void Write_BytesEqualFormatAsUtf8()
    {
        using MemoryStream stream = new();

        RunSummaryWriter.Write(stream, Sample());

        Assert.Equal(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(RunSummaryWriter.Format(Sample())), stream.ToArray());
    }

    // Proves a null stream is an ArgumentNullException naming "stream".
    [Fact]
    public void Write_NullStream_Throws()
    {
        Assert.Throws<ArgumentNullException>("stream", () => RunSummaryWriter.Write(null!, Sample()));
    }
}
