using System.Net;
using System.Text.Json;

using PromptToPixels.Api.Requests;
using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>POST /jobs</c> for bodies that are read but refused by the request rules, in memory: each rule on its own,
/// several rules at once, and the exact set of keys and sentences in the 400.
/// </summary>
/// <remarks>
/// Interview angle: one 400 that tells the client everything at once. The validator returns every broken rule, and the
/// 400 groups them by field, in rule order, with fixed sentences that never hold the client's text. Each row also
/// checks that nothing was stored. The three refused rating tags appear only in their own rows, and the row that
/// combines a tag with another rule takes its tag from the Domain's constant.
/// </remarks>
public class CreateJobValidationTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // A prompt one character longer than the limit, with the marker word at its start.
    private static readonly string TooLongPrompt = RequestBody.Marker + new string('a', 2001 - RequestBody.Marker.Length);

    // A prompt one character longer than the limit that also holds the character with code zero.
    private static readonly string TooLongPromptWithNullCharacter =
        RequestBody.Marker + "\u0000" + new string('a', 2000 - RequestBody.Marker.Length);

    // Proves each refused body gives 400 with a problem details body, the status member 400, no prompt text, an
    // unchanged job count, and exactly the listed keys, each with its listed sentences in rule order.
    [Theory]
    [InlineData("EmptyObject")]
    [InlineData("PromptNull")]
    [InlineData("PromptEmpty")]
    [InlineData("PromptSpaces")]
    [InlineData("PromptTooLong")]
    [InlineData("PromptNullCharacter")]
    [InlineData("PromptSensitiveTag")]
    [InlineData("PromptNsfwTag")]
    [InlineData("PromptExplicitTag")]
    [InlineData("SeedMinusOne")]
    [InlineData("SeedSmallestLong")]
    [InlineData("WorkflowNameUnknown")]
    [InlineData("WorkflowNameOtherCase")]
    [InlineData("WorkflowNameEmpty")]
    [InlineData("ThreeFieldsFailing")]
    [InlineData("TooLongWithNullCharacter")]
    [InlineData("NullCharacterWithRatingTag")]
    [InlineData("OneFieldFailing")]
    public async Task Post_RefusedRequest_Answers400WithListedErrors(string caseName)
    {
        (string json, string? marker, Dictionary<string, string[]> expected) = Case(caseName);
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        int before = await fixture.CountJobsAsync(Environments.Development);

        using ByteArrayContent content = RequestBody.Json(json);
        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        JsonElement problem = await ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, marker);
        Assert.Equal(before, await fixture.CountJobsAsync(Environments.Development));

        JsonElement errors = problem.GetProperty("errors");
        string[] keys = [.. errors.EnumerateObject().Select(static member => member.Name).Order(StringComparer.Ordinal)];
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), keys);
        foreach ((string key, string[] messages) in expected)
        {
            Assert.Equal(messages, errors.GetProperty(key).EnumerateArray().Select(static message => message.GetString()));
        }
    }

    // The body, the text that must not come back (null when the body holds no prompt text), and the expected errors of
    // a case.
    private static (string Json, string? Marker, Dictionary<string, string[]> Expected) Case(string caseName)
    {
        string marked = RequestBody.JsonString(RequestBody.MarkedPrompt);
        return caseName switch
        {
            "EmptyObject" => ("{}", null, Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptMissing)),
            "PromptNull" => ("{\"prompt\":null}", null, Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptMissing)),
            "PromptEmpty" => ("{\"prompt\":\"\"}", null, Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptMissing)),
            "PromptSpaces" => ("{\"prompt\":\"   \"}", null, Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptMissing)),
            "PromptTooLong" => (
                RequestBody.PromptOnly(TooLongPrompt),
                RequestBody.Marker,
                Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptTooLong)),
            "PromptNullCharacter" => (
                RequestBody.PromptOnly(RequestBody.MarkedPrompt + "\u0000"),
                RequestBody.Marker,
                Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptHasNullCharacter)),
            "PromptSensitiveTag" => (
                RequestBody.PromptOnly(RequestBody.MarkedPrompt + ", sensitive"),
                RequestBody.Marker,
                Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptHasRatingTag)),
            "PromptNsfwTag" => (
                RequestBody.PromptOnly(RequestBody.MarkedPrompt + ", nsfw"),
                RequestBody.Marker,
                Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptHasRatingTag)),
            "PromptExplicitTag" => (
                RequestBody.PromptOnly(RequestBody.MarkedPrompt + ", explicit"),
                RequestBody.Marker,
                Errors(RequestValidationErrors.PromptKey, RequestValidationErrors.PromptHasRatingTag)),
            "SeedMinusOne" => (
                "{\"prompt\":" + marked + ",\"seed\":-1}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.SeedKey, RequestValidationErrors.SeedOutOfRange)),
            "SeedSmallestLong" => (
                "{\"prompt\":" + marked + ",\"seed\":-9223372036854775808}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.SeedKey, RequestValidationErrors.SeedOutOfRange)),
            "WorkflowNameUnknown" => (
                "{\"prompt\":" + marked + ",\"workflowName\":\"upscale\"}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.WorkflowNameKey, RequestValidationErrors.WorkflowNameUnknown)),
            "WorkflowNameOtherCase" => (
                "{\"prompt\":" + marked + ",\"workflowName\":\"Text-To-Image\"}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.WorkflowNameKey, RequestValidationErrors.WorkflowNameUnknown)),
            "WorkflowNameEmpty" => (
                "{\"prompt\":" + marked + ",\"workflowName\":\"\"}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.WorkflowNameKey, RequestValidationErrors.WorkflowNameUnknown)),
            "ThreeFieldsFailing" => (
                "{\"prompt\":" + RequestBody.JsonString(TooLongPrompt) + ",\"seed\":-1,\"workflowName\":\"upscale\"}",
                RequestBody.Marker,
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    [RequestValidationErrors.PromptKey] = [RequestValidationErrors.PromptTooLong],
                    [RequestValidationErrors.SeedKey] = [RequestValidationErrors.SeedOutOfRange],
                    [RequestValidationErrors.WorkflowNameKey] = [RequestValidationErrors.WorkflowNameUnknown],
                }),
            "TooLongWithNullCharacter" => (
                RequestBody.PromptOnly(TooLongPromptWithNullCharacter),
                RequestBody.Marker,
                Errors(
                    RequestValidationErrors.PromptKey,
                    RequestValidationErrors.PromptTooLong,
                    RequestValidationErrors.PromptHasNullCharacter)),
            "NullCharacterWithRatingTag" => (
                RequestBody.PromptOnly(RequestBody.MarkedPrompt + "\u0000, " + RatingTags.Sensitive),
                RequestBody.Marker,
                Errors(
                    RequestValidationErrors.PromptKey,
                    RequestValidationErrors.PromptHasNullCharacter,
                    RequestValidationErrors.PromptHasRatingTag)),
            "OneFieldFailing" => (
                "{\"prompt\":" + marked + ",\"seed\":7,\"workflowName\":\"upscale\"}",
                RequestBody.Marker,
                Errors(RequestValidationErrors.WorkflowNameKey, RequestValidationErrors.WorkflowNameUnknown)),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
    }

    // Expected errors with one key and its sentences, in order.
    private static Dictionary<string, string[]> Errors(string key, params string[] messages)
    {
        return new Dictionary<string, string[]>(StringComparer.Ordinal) { [key] = messages };
    }
}
