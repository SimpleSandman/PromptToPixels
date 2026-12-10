using System.Net;
using System.Net.Http.Headers;
using System.Text;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>POST /jobs</c> for bodies that cannot be read as a job request, in memory, in Development and in
/// Production: missing, cut off, or of the wrong JSON shape, with unknown or repeated members, values that do not fit
/// their type, bad text, and a wrong or missing content type.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: a refused body is answered by the framework before any code of this project runs, so these tests
/// pin only what a client can rely on: the status, the problem details content type, the <c>status</c> member, that
/// the body does not echo the client's text, and that nothing was stored. The wording the framework writes is never
/// asserted. Each case runs in both environments, because the default for a failed binding differs between them.
/// </para>
/// <para>
/// Observation rows: no documentation page that was read gives the result of a fractional or exponent seed, a boolean
/// seed, an unpaired surrogate, invalid UTF-8, a missing content type, a missing JSON <c>Accept</c>, or a body above
/// the server's limit on the in-memory server. Each such test accepts only the outcomes its row allows and pins the one
/// seen. The behavior was observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16 and
/// Microsoft.AspNetCore.Mvc.Testing 10.0.15, and is not documented.
/// </para>
/// </remarks>
public class CreateJobBodyTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // A number that stands for the client's text in the case with a numeric prompt. It cannot appear in a generated
    // body by chance.
    private const string NumericPrompt = "7070707070707";

    // Proves each unreadable body gives the general 400: a problem details body with the status member 400, none of
    // the client's text, and an unchanged job count.
    [Theory]
    [InlineData("Development", "NoBody")]
    [InlineData("Production", "NoBody")]
    [InlineData("Development", "NullBody")]
    [InlineData("Production", "NullBody")]
    [InlineData("Development", "CutOff")]
    [InlineData("Production", "CutOff")]
    [InlineData("Development", "ArrayBody")]
    [InlineData("Production", "ArrayBody")]
    [InlineData("Development", "StringBody")]
    [InlineData("Production", "StringBody")]
    [InlineData("Development", "UnknownMember")]
    [InlineData("Production", "UnknownMember")]
    [InlineData("Development", "PromptTwice")]
    [InlineData("Production", "PromptTwice")]
    [InlineData("Development", "SeedAboveLong")]
    [InlineData("Production", "SeedAboveLong")]
    [InlineData("Development", "PromptAsNumber")]
    [InlineData("Production", "PromptAsNumber")]
    [InlineData("Development", "SeedAsLetters")]
    [InlineData("Production", "SeedAsLetters")]
    public async Task Post_UnreadableBody_AnswersGeneral400(string environmentName, string caseName)
    {
        (byte[] body, string? clientText) = Case(caseName);

        await AssertGeneral400Async(environmentName, RequestBody.Bytes(body, RequestBody.JsonMediaType), clientText);
    }

    // Proves, as an observation, that a seed of 1.5, 1e3, or true, a prompt with an unpaired surrogate written as an
    // escape, and a body with bytes that are not valid UTF-8 each give the general 400, the only outcome allowed.
    // Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Theory]
    [InlineData("Development", "SeedFraction")]
    [InlineData("Production", "SeedFraction")]
    [InlineData("Development", "SeedExponent")]
    [InlineData("Production", "SeedExponent")]
    [InlineData("Development", "SeedTrue")]
    [InlineData("Production", "SeedTrue")]
    [InlineData("Development", "UnpairedSurrogate")]
    [InlineData("Production", "UnpairedSurrogate")]
    [InlineData("Development", "InvalidUtf8")]
    [InlineData("Production", "InvalidUtf8")]
    public async Task Post_OddValue_AnswersGeneral400(string environmentName, string caseName)
    {
        (byte[] body, string? clientText) = Case(caseName);

        await AssertGeneral400Async(environmentName, RequestBody.Bytes(body, RequestBody.JsonMediaType), clientText);
    }

    // Proves valid JSON text sent as text/plain gives 415 with a problem details body, the status member 415, and an
    // unchanged job count.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Post_TextPlain_Answers415(string environmentName)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();
        int before = await fixture.CountJobsAsync(environmentName);
        using ByteArrayContent content =
            RequestBody.Bytes(Encoding.UTF8.GetBytes(RequestBody.PromptOnly(RequestBody.MarkedPrompt)), "text/plain");

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.UnsupportedMediaType, RequestBody.Marker);
        Assert.Equal(before, await fixture.CountJobsAsync(environmentName));
    }

    // Proves, as an observation, that a body with no content type header gives 415, the only outcome allowed, and that
    // nothing is stored. Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Post_NoContentType_Answers415(string environmentName)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();
        int before = await fixture.CountJobsAsync(environmentName);
        using ByteArrayContent content =
            RequestBody.Bytes(Encoding.UTF8.GetBytes(RequestBody.PromptOnly(RequestBody.MarkedPrompt)), mediaType: null);

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal(before, await fixture.CountJobsAsync(environmentName));
    }

    // Proves, as an observation, that a cut-off body with an Accept header that excludes JSON gives 400, the only
    // outcome allowed, and pins whether the body is empty: it was not, and its content type was text/plain. Its wording
    // is not asserted. Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Fact]
    public async Task Post_CutOffBodyAcceptingTextOnly_Answers400()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, "/jobs")
        {
            Content = RequestBody.Json("{\"prompt\":\"" + RequestBody.MarkedPrompt),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(body);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
    }

    // Proves, as an observation, what a prompt of 100,000 characters gives on the in-memory server: 400 or 413 are
    // allowed, and the one seen, 400, is pinned. So the in-memory tests do not show the body limit. Observed on
    // 2026-12-10 with Microsoft.AspNetCore.App 10.0.16 and Microsoft.AspNetCore.Mvc.Testing 10.0.15, not documented.
    [Fact]
    public async Task Post_HugePromptInMemory_AnswersPinnedStatus()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        string prompt = RequestBody.Marker + new string('a', 100_000 - RequestBody.Marker.Length);
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(prompt));

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Posts the content to the host of the environment and asserts the general 400: a problem details body with the
    // status member 400 and none of the client's text, and no job stored.
    private async Task AssertGeneral400Async(string environmentName, ByteArrayContent content, string? clientText)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();
        int before = await fixture.CountJobsAsync(environmentName);

        using (content)
        {
            using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

            await ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, clientText);
        }

        Assert.Equal(before, await fixture.CountJobsAsync(environmentName));
    }

    // The bytes of a case's body, and the client's text that must not come back (null when the body holds none).
    private static (byte[] Body, string? ClientText) Case(string caseName)
    {
        string marked = RequestBody.JsonString(RequestBody.MarkedPrompt);
        return caseName switch
        {
            "NoBody" => ([], null),
            "NullBody" => (Utf8("null"), null),
            "CutOff" => (Utf8("{\"prompt\":\"" + RequestBody.MarkedPrompt), RequestBody.Marker),
            "ArrayBody" => (Utf8("[" + marked + "]"), RequestBody.Marker),
            "StringBody" => (Utf8(marked), RequestBody.Marker),
            "UnknownMember" => (Utf8("{\"prompt\":" + marked + ",\"colour\":\"blue\"}"), RequestBody.Marker),
            "PromptTwice" => (Utf8("{\"prompt\":" + marked + ",\"prompt\":" + marked + "}"), RequestBody.Marker),
            "SeedAboveLong" => (Utf8("{\"prompt\":" + marked + ",\"seed\":9223372036854775808}"), RequestBody.Marker),
            "PromptAsNumber" => (Utf8("{\"prompt\":" + NumericPrompt + "}"), NumericPrompt),
            "SeedAsLetters" => (Utf8("{\"prompt\":" + marked + ",\"seed\":\"abc\"}"), RequestBody.Marker),
            "SeedFraction" => (Utf8("{\"prompt\":" + marked + ",\"seed\":1.5}"), RequestBody.Marker),
            "SeedExponent" => (Utf8("{\"prompt\":" + marked + ",\"seed\":1e3}"), RequestBody.Marker),
            "SeedTrue" => (Utf8("{\"prompt\":" + marked + ",\"seed\":true}"), RequestBody.Marker),

            // The six ASCII characters of the escape, so the JSON text names a lone high surrogate.
            "UnpairedSurrogate" => (Utf8("{\"prompt\":\"" + RequestBody.MarkedPrompt + " \\uD800\"}"), RequestBody.Marker),

            // 0xC3 starts a two-byte sequence, and 0x28 cannot continue one, so the string is not valid UTF-8.
            "InvalidUtf8" => (
                [.. Utf8("{\"prompt\":\"" + RequestBody.MarkedPrompt + " "), 0xC3, 0x28, .. Utf8("\"}")],
                RequestBody.Marker),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
    }

    // The UTF-8 bytes of a text.
    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }
}
