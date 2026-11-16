using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests HistoryParser against the two captured GET /history/{prompt_id} responses (pending and completed) and
/// against hand-written entries for shapes no capture has: an unsuccessful job, an output node without images, and
/// broken responses.
/// </summary>
/// <remarks>
/// Interview angle: "not there yet" versus "broken". ComfyUI answers with an empty object until a job finishes, so
/// null is a normal result that keeps the caller polling, while an entry that is there but malformed must fail at
/// once with the JSON path named. Mixing the two up would either poll a broken response until the timeout or treat
/// a running job as an error.
/// </remarks>
public class HistoryParserTests
{
    // The key of the entry in history.completed.json.
    private const string CapturedPromptId = "81e2c3ea-7502-46f9-81a9-df48169e4abe";

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // A hand-written entry for prompt "p1" with a valid status and the given raw JSON as the "outputs" value, so a
    // test changes only the outputs part.
    private static string WithOutputs(string outputsJson)
    {
        return """{"p1":{"status":{"status_str":"success","completed":true},"outputs":""" + outputsJson + "}}";
    }

    // Proves the captured answer for a queued or running job (an empty object) is null, which tells the caller to
    // keep waiting.
    [Fact]
    public void Parse_PendingFixture_ReturnsNull()
    {
        Assert.Null(HistoryParser.Parse(ReadFixture("history.pending.json"), CapturedPromptId));
    }

    // Proves the captured finished job reads as completed and successful, with its one saved image pointed at
    // exactly. The echoed workflow, status messages, meta, and image metadata are all ignored.
    [Fact]
    public void Parse_CompletedFixture_ReadsEntry()
    {
        HistoryEntry? entry = HistoryParser.Parse(ReadFixture("history.completed.json"), CapturedPromptId);

        Assert.NotNull(entry);
        Assert.Equal(CapturedPromptId, entry.PromptId);
        Assert.True(entry.Completed);
        Assert.Equal("success", entry.StatusText);
        Assert.True(entry.Succeeded);
        Assert.Equal(new OutputImage("46", "prompt-to-pixels_00002_.png", "prompt-to-pixels", "output"), Assert.Single(entry.Images));
    }

    // Proves the entry is looked up by the exact prompt id: the same response asked about another id has no entry.
    [Fact]
    public void Parse_CompletedFixtureWithOtherId_ReturnsNull()
    {
        Assert.Null(HistoryParser.Parse(ReadFixture("history.completed.json"), "00000000-0000-0000-0000-000000000000"));
    }

    // Proves an entry that did not complete and reports "error" is not Succeeded and has no images. No capture of a
    // failed job exists, so this shape is hand-written (see the README).
    [Fact]
    public void Parse_EntryNotCompleted_IsNotSucceededAndHasNoImages()
    {
        HistoryEntry? entry = HistoryParser.Parse("""{"p1":{"status":{"status_str":"error","completed":false},"outputs":{}}}""", "p1");

        Assert.NotNull(entry);
        Assert.Equal("p1", entry.PromptId);
        Assert.False(entry.Completed);
        Assert.Equal("error", entry.StatusText);
        Assert.False(entry.Succeeded);
        Assert.Empty(entry.Images);
    }

    // Proves an output node with no "images" property is skipped while an image node beside it is still read, so
    // the skip is per node and not a reason to drop the whole outputs object.
    [Fact]
    public void Parse_OutputNodeWithoutImages_IsSkipped()
    {
        HistoryEntry? entry = HistoryParser.Parse(
            WithOutputs("""{"7":{},"46":{"images":[{"filename":"a.png","subfolder":"","type":"output"}]}}"""),
            "p1");

        Assert.NotNull(entry);
        Assert.Equal(new OutputImage("46", "a.png", "", "output"), Assert.Single(entry.Images));
    }

    // Proves each broken shape of the entry is rejected with the JSON path named: a root that is not an object, an
    // entry that is not an object, no "status", a "completed" that is a string rather than a boolean, no
    // "status_str", no "outputs", and an image with no "filename".
    [Theory]
    [InlineData("""[]""", "ComfyUI /history response is not a JSON object.")]
    [InlineData("""{"p1":1}""", "ComfyUI /history response field \"p1\" is not an object.")]
    [InlineData("""{"p1":{"outputs":{}}}""", "ComfyUI /history response field \"p1.status\" is missing or is not an object.")]
    [InlineData("""{"p1":{"status":{"status_str":"success","completed":"true"},"outputs":{}}}""", "ComfyUI /history response field \"p1.status.completed\" is missing or is not a boolean.")]
    [InlineData("""{"p1":{"status":{"completed":true},"outputs":{}}}""", "ComfyUI /history response field \"p1.status.status_str\" is missing or is not a string.")]
    [InlineData("""{"p1":{"status":{"status_str":"success","completed":true}}}""", "ComfyUI /history response field \"p1.outputs\" is missing or is not an object.")]
    [InlineData("""{"p1":{"status":{"status_str":"success","completed":true},"outputs":{"46":{"images":[{"subfolder":"","type":"output"}]}}}}""", "ComfyUI /history response field \"p1.outputs.46.images[0].filename\" is missing or is not a string.")]
    public void Parse_MalformedEntry_NamesTheField(string json, string expectedMessage)
    {
        FormatException ex = Assert.Throws<FormatException>(() => HistoryParser.Parse(json, "p1"));

        Assert.Equal(expectedMessage, ex.Message);
    }

    // Proves each level inside "outputs" is checked and named: an output node that is not an object, "images" that
    // is not an array, and an image that is not an object. "images": null shows a present-but-null field is broken,
    // not "no images".
    [Theory]
    [InlineData("""{"46":[]}""", "p1.outputs.46\" is not an object.")]
    [InlineData("""{"46":{"images":null}}""", "p1.outputs.46.images\" is not an array.")]
    [InlineData("""{"46":{"images":["a.png"]}}""", "p1.outputs.46.images[0]\" is not an object.")]
    public void Parse_MalformedOutputs_NamesTheField(string outputsJson, string expectedEnding)
    {
        FormatException ex = Assert.Throws<FormatException>(() => HistoryParser.Parse(WithOutputs(outputsJson), "p1"));

        Assert.Equal("ComfyUI /history response field \"" + expectedEnding, ex.Message);
    }

    // Proves malformed JSON becomes a FormatException with the JsonException kept as InnerException.
    [Fact]
    public void Parse_InvalidJson_ThrowsFormatException()
    {
        FormatException ex = Assert.Throws<FormatException>(() => HistoryParser.Parse("{not json", "p1"));

        Assert.Equal("ComfyUI /history response is not valid JSON.", ex.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
    }

    // Proves a null response body is an ArgumentNullException naming "json": a caller bug, not a broken response.
    [Fact]
    public void Parse_NullJson_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("json", () => HistoryParser.Parse(null!, "p1"));
    }

    // Proves an empty prompt id is an ArgumentException naming "promptId". No real entry has an empty key, so the
    // lookup could only ever return null and hide the caller's bug.
    [Fact]
    public void Parse_EmptyPromptId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>("promptId", () => HistoryParser.Parse("{}", ""));
    }
}
