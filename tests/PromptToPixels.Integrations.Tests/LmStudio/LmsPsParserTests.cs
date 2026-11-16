using PromptToPixels.Integrations.LmStudio;

using Xunit;

namespace PromptToPixels.Integrations.Tests.LmStudio;

/// <summary>
/// Tests LmsPsParser against the two captured <c>lms ps --json</c> outputs (nothing loaded, one model loaded) and
/// against hand-written broken outputs.
/// </summary>
/// <remarks>
/// Interview angle: contract testing a CLI's machine-readable output. The happy paths use what <c>lms</c> really
/// printed, byte for byte, so the parser is shown to match the tool rather than a guess about it. The loaded fixture
/// carries twenty fields the parser never reads, which proves extra fields are ignored. The failure tests show a
/// broken output fails at once, naming the JSON path, instead of a NullReferenceException in the controller.
/// </remarks>
public class LmsPsParserTests
{
    // A hand-written entry with every required field, for tests that need one valid element before a broken one.
    private const string ValidEntry = """{"identifier":"model-a","modelKey":"model-a","status":"idle","contextLength":4096,"sizeBytes":1}""";

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // Proves the captured output with nothing loaded ("[]" and a newline) parses to an empty list, not an error.
    [Fact]
    public void Parse_EmptyFixture_ReturnsEmptyList()
    {
        IReadOnlyList<LoadedModel> models = LmsPsParser.Parse(ReadFixture("lms_ps.empty.json"));

        Assert.Empty(models);
    }

    // Proves the captured output with one model loaded parses to exactly that model, with the exact values from the file.
    // Record equality compares all five fields at once.
    [Fact]
    public void Parse_LoadedFixture_ReadsOneModel()
    {
        IReadOnlyList<LoadedModel> models = LmsPsParser.Parse(ReadFixture("lms_ps.loaded.json"));

        LoadedModel model = Assert.Single(models);
        Assert.Equal(new LoadedModel("qwen/qwen3.5-9b", "qwen/qwen3.5-9b", "idle", 8192, 6_548_927_711L), model);
    }

    // Proves entries come back in the order of the output. The identifiers are in reverse alphabetical order, so a
    // parser that sorted them would fail.
    [Fact]
    public void Parse_TwoEntries_KeepsOutputOrder()
    {
        const string json = """
            [{"identifier":"model-b","modelKey":"key-b","status":"idle","contextLength":2048,"sizeBytes":20},
             {"identifier":"model-a","modelKey":"key-a","status":"idle","contextLength":4096,"sizeBytes":10}]
            """;

        IReadOnlyList<LoadedModel> models = LmsPsParser.Parse(json);

        LoadedModel[] expected =
        [
            new LoadedModel("model-b", "key-b", "idle", 2048, 20),
            new LoadedModel("model-a", "key-a", "idle", 4096, 10),
        ];
        Assert.Equal(expected, models);
    }

    // Proves each kind of broken output fails with a message naming the problem and its JSON path. The whole message is
    // compared, so each row also shows which check fired: "missing or not a whole number" and "negative" both name the
    // same path, and only the exact text tells them apart.
    [Theory]
    [InlineData("""{"identifier":"model-a"}""", "lms ps --json output is not a JSON array.")]
    [InlineData("[" + ValidEntry + ",5]", "lms ps --json output field \"[1]\" is not an object.")]
    [InlineData("""[{"modelKey":"a","status":"idle","contextLength":1,"sizeBytes":1}]""", "lms ps --json output field \"[0].identifier\" is missing or is not a string.")]
    [InlineData("""[{"identifier":7,"modelKey":"a","status":"idle","contextLength":1,"sizeBytes":1}]""", "lms ps --json output field \"[0].identifier\" is missing or is not a string.")]
    [InlineData("""[{"identifier":"a","status":"idle","contextLength":1,"sizeBytes":1}]""", "lms ps --json output field \"[0].modelKey\" is missing or is not a string.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","contextLength":1,"sizeBytes":1}]""", "lms ps --json output field \"[0].status\" is missing or is not a string.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","sizeBytes":1}]""", "lms ps --json output field \"[0].contextLength\" is missing or is not a whole number.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","contextLength":8192.5,"sizeBytes":1}]""", "lms ps --json output field \"[0].contextLength\" is missing or is not a whole number.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","contextLength":-1,"sizeBytes":1}]""", "lms ps --json output field \"[0].contextLength\" is negative.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","contextLength":1}]""", "lms ps --json output field \"[0].sizeBytes\" is missing or is not a whole number.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","contextLength":1,"sizeBytes":-1}]""", "lms ps --json output field \"[0].sizeBytes\" is negative.")]
    [InlineData("""[{"identifier":"a","modelKey":"a","status":"idle","contextLength":1,"sizeBytes":"6548927711"}]""", "lms ps --json output field \"[0].sizeBytes\" is missing or is not a whole number.")]
    public void Parse_Malformed_NamesThePath(string json, string expectedMessage)
    {
        FormatException ex = Assert.Throws<FormatException>(() => LmsPsParser.Parse(json));

        Assert.Equal(expectedMessage, ex.Message);
    }

    // Proves text that is not JSON, including an empty string (what a command that printed nothing would give), becomes
    // a FormatException with the JsonException kept inside. Callers handle one exception type for unusable output.
    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    public void Parse_InvalidJson_ThrowsFormatException(string json)
    {
        FormatException ex = Assert.Throws<FormatException>(() => LmsPsParser.Parse(json));

        Assert.Equal("lms ps --json output is not valid JSON.", ex.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
    }

    // Proves a null argument is an ArgumentNullException naming "json", not a FormatException. Null is a caller bug,
    // while a FormatException means lms printed something the parser can't use.
    [Fact]
    public void Parse_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("json", () => LmsPsParser.Parse(null!));
    }
}
