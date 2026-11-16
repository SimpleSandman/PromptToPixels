using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests PromptResponseParser against the three captured POST /prompt responses (one accepted, two rejected with
/// HTTP 400) and against broken responses that would leave the client without a prompt id or a readable reason.
/// </summary>
/// <remarks>
/// Interview angle: the error path is part of the contract. The rejection tests run on real HTTP 400 bodies, so the
/// one-line node error a user would see ("90:76 (KSampler): Value not in list: ...") is pinned to what ComfyUI
/// actually sends. The malformed cases show a broken response fails with a message naming the JSON path, instead of
/// an InvalidOperationException or a half-filled rejection.
/// </remarks>
public class PromptResponseParserTests
{
    // The prompt id in prompt.accepted.json, and the key of the entry in history.completed.json.
    private const string CapturedPromptId = "81e2c3ea-7502-46f9-81a9-df48169e4abe";

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // A rejection with a valid "error" object and the given raw JSON as the "node_errors" value, so a test changes
    // only the node errors part.
    private static string WithNodeErrors(string nodeErrorsJson)
    {
        return """{"error":{"type":"t","message":"m"},"node_errors":""" + nodeErrorsJson + "}";
    }

    // Proves the real accepted response yields its prompt id, with "number" and the empty "node_errors" ignored.
    [Fact]
    public void ParseAccepted_AcceptedFixture_ReturnsPromptId()
    {
        Assert.Equal(CapturedPromptId, PromptResponseParser.ParseAccepted(ReadFixture("prompt.accepted.json")));
    }

    // Proves a prompt id that is missing, null, a number, or empty is rejected with the field named. An empty id
    // can't be looked up in /history, so it counts as broken rather than being passed on.
    [Theory]
    [InlineData("""{"number":2}""")]
    [InlineData("""{"prompt_id":null}""")]
    [InlineData("""{"prompt_id":5}""")]
    [InlineData("""{"prompt_id":""}""")]
    public void ParseAccepted_BadPromptId_ThrowsFormatException(string json)
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseAccepted(json));

        Assert.Equal("ComfyUI /prompt response field \"prompt_id\" is missing, empty, or not a string.", ex.Message);
    }

    // Proves malformed JSON becomes a FormatException with the JsonException kept as InnerException, so callers
    // handle one exception type for any response they can't use.
    [Fact]
    public void ParseAccepted_InvalidJson_ThrowsFormatException()
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseAccepted("{not json"));

        Assert.Equal("ComfyUI /prompt response is not valid JSON.", ex.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
    }

    // Proves valid JSON that is not an object is rejected with a clear message. Without the check, TryGetProperty
    // would throw InvalidOperationException on an array, which is the wrong exception type.
    [Fact]
    public void ParseAccepted_RootNotObject_ThrowsFormatException()
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseAccepted("[]"));

        Assert.Equal("ComfyUI /prompt response is not a JSON object.", ex.Message);
    }

    // Proves the real missing_node_type rejection reads its type and exact message, and that its empty
    // "node_errors" object gives no node error lines. The "details" and "extra_info" fields are ignored.
    [Fact]
    public void ParseRejection_MissingNodeTypeFixture_ReadsTypeAndMessage()
    {
        PromptRejection rejection = PromptResponseParser.ParseRejection(ReadFixture("prompt.missing_node_type.json"));

        Assert.Equal("missing_node_type", rejection.ErrorType);
        Assert.Equal("Node 'NoSuchNodeForCapture' not found. The custom node may not be installed.", rejection.Message);
        Assert.Empty(rejection.NodeErrors);
    }

    // Proves the real failed-validation rejection becomes exactly one line naming the node id, its class type, the
    // message, and the details. This is the line a user reads to find the bad input.
    [Fact]
    public void ParseRejection_FailedValidationFixture_ReadsNodeError()
    {
        PromptRejection rejection = PromptResponseParser.ParseRejection(ReadFixture("prompt.failed_validation.json"));

        Assert.Equal("prompt_outputs_failed_validation", rejection.ErrorType);
        Assert.Equal("Prompt outputs failed validation", rejection.Message);
        Assert.Equal(
            "90:76 (KSampler): Value not in list: sampler_name: 'no_such_sampler_for_capture' not in (list of length 45)",
            Assert.Single(rejection.NodeErrors));
    }

    // Proves a rejection with no "error" object, an "error" that is not an object, no "error.type", or a
    // "node_errors" that is not an object is rejected with the JSON path named.
    [Theory]
    [InlineData("""{"node_errors":{}}""", "error\" is missing or is not an object.")]
    [InlineData("""{"error":"oops","node_errors":{}}""", "error\" is missing or is not an object.")]
    [InlineData("""{"error":{"message":"m"},"node_errors":{}}""", "error.type\" is missing or is not a string.")]
    [InlineData("""{"error":{"type":"t","message":"m"},"node_errors":[]}""", "node_errors\" is not an object.")]
    public void ParseRejection_MalformedResponse_NamesTheField(string json, string expectedEnding)
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseRejection(json));

        Assert.Equal("ComfyUI /prompt response field \"" + expectedEnding, ex.Message);
    }

    // Proves each level inside "node_errors" is checked and named: a node entry that is not an object, "errors"
    // that is not an array, an error that is not an object, and "details" that is present but not a string. The
    // last case uses JSON null, which shows a present-but-null optional field is broken, not "no details".
    [Theory]
    [InlineData("""{"5":[]}""", "node_errors.5\" is not an object.")]
    [InlineData("""{"5":{"class_type":"KSampler","errors":{}}}""", "node_errors.5.errors\" is missing or is not an array.")]
    [InlineData("""{"5":{"class_type":"KSampler","errors":["x"]}}""", "node_errors.5.errors[0]\" is not an object.")]
    [InlineData("""{"5":{"class_type":"KSampler","errors":[{"message":"m","details":null}]}}""", "node_errors.5.errors[0].details\" is not a string.")]
    public void ParseRejection_MalformedNodeErrorEntry_NamesTheField(string nodeErrorsJson, string expectedEnding)
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseRejection(WithNodeErrors(nodeErrorsJson)));

        Assert.Equal("ComfyUI /prompt response field \"" + expectedEnding, ex.Message);
    }

    // Proves valid JSON that is not an object is rejected with a clear message rather than an
    // InvalidOperationException from TryGetProperty.
    [Fact]
    public void ParseRejection_RootNotObject_ThrowsFormatException()
    {
        FormatException ex = Assert.Throws<FormatException>(() => PromptResponseParser.ParseRejection("[]"));

        Assert.Equal("ComfyUI /prompt response is not a JSON object.", ex.Message);
    }

    // Proves a rejection with no "node_errors" property at all means no node errors, not a broken response. The
    // captures always send the property, so this pins the rule for a response that leaves it out.
    [Fact]
    public void ParseRejection_NoNodeErrors_ReturnsEmptyList()
    {
        PromptRejection rejection = PromptResponseParser.ParseRejection("""{"error":{"type":"t","message":"m"}}""");

        Assert.Equal("t", rejection.ErrorType);
        Assert.Equal("m", rejection.Message);
        Assert.Empty(rejection.NodeErrors);
    }

    // Proves an error with no "details" and one with empty "details" both give a line with no ": details" suffix,
    // and that lines keep the response order. Node "9" comes before node "3", so a sorted result would fail.
    [Fact]
    public void ParseRejection_MissingOrEmptyDetails_OmitsSuffixAndKeepsOrder()
    {
        string json = WithNodeErrors("""
            {"9":{"class_type":"SaveImage","errors":[{"message":"Required input is missing"}]},
             "3":{"class_type":"KSampler","errors":[{"message":"Value not in list","details":""}]}}
            """);

        PromptRejection rejection = PromptResponseParser.ParseRejection(json);

        Assert.Equal(new[] { "9 (SaveImage): Required input is missing", "3 (KSampler): Value not in list" }, rejection.NodeErrors);
    }

    // Proves a null argument is an ArgumentNullException naming "json", not a FormatException. Null is a caller bug,
    // while a FormatException means ComfyUI sent something the client can't use.
    [Fact]
    public void ParseAccepted_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("json", () => PromptResponseParser.ParseAccepted(null!));
    }

    // Proves the same null rule for the rejection parser.
    [Fact]
    public void ParseRejection_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("json", () => PromptResponseParser.ParseRejection(null!));
    }
}
