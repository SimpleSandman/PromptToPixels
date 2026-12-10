using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

using PromptToPixels.Api.Tests.Http;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Tests the API on Kestrel at the loopback address, on a port the system picks: that the host starts there with the
/// scratch override and answers, and the request body limit of 65,536 bytes on both sides of the edge, with and without
/// a Content-Length header.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: some limits only exist on the real server. The API sets its request body limit on Kestrel's
/// options, so these tests start Kestrel itself inside the test process instead of the in-memory server. The first test
/// is the probe that the setup works at all: the fixture binds the loopback address with port 0, starts the server,
/// checks the database name, and only then makes a client.
/// </para>
/// <para>
/// A body of the form <c>{"prompt":"..."}</c> is 13 bytes plus the prompt, so a prompt of 65,523 ASCII characters gives
/// exactly 65,536 bytes and one more gives 65,537. The chunked row is an observation row: no page that was read gives
/// the answer to a body over the limit with no Content-Length. It allows only 413. Observed on 2026-12-10 with
/// Microsoft.AspNetCore.App 10.0.16, not documented.
/// </para>
/// </remarks>
public class KestrelBodyLimitTests(KestrelApiFixture fixture) : IClassFixture<KestrelApiFixture>
{
    // The bytes of {"prompt":" and "} around the prompt.
    private const int EnvelopeBytes = 13;

    // Proves a Development host on Kestrel starts with the scratch override, passes the guard in the fixture, and
    // answers GET of an unknown job with 404.
    [Fact]
    public async Task Kestrel_UnknownJob_Answers404()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Proves a valid small POST on Kestrel answers 202.
    [Fact]
    public async Task Kestrel_SmallPost_Answers202()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // Proves a body of exactly 65,536 bytes reaches the app: its prompt is too long, so the answer is the 400 with
    // errors.prompt, not a 413.
    [Fact]
    public async Task Kestrel_BodyAtLimit_ReachesValidation()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        byte[] body = BodyOfSize(65_536);
        Assert.Equal(65_536, body.Length);
        using ByteArrayContent content = RequestBody.Bytes(body, RequestBody.JsonMediaType);

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        JsonElement problem = await ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, RequestBody.Marker);
        Assert.True(problem.GetProperty("errors").TryGetProperty("prompt", out _));
    }

    // Proves a body of 65,537 bytes with a Content-Length header answers 413, with no prompt text in the body. The body
    // seen was a problem details body with the status member 413, which is pinned here by its content type and its
    // status member only. Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Fact]
    public async Task Kestrel_BodyOverLimitWithLength_Answers413()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        byte[] body = BodyOfSize(65_537);
        using ByteArrayContent content = RequestBody.Bytes(body, RequestBody.JsonMediaType);
        Assert.Equal(65_537L, content.Headers.ContentLength);

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, RequestBody.Marker);
    }

    // Proves, as an observation, that the same 65,537 bytes sent in chunks, with no Content-Length header, answer 413,
    // the only outcome allowed. Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Fact]
    public async Task Kestrel_BodyOverLimitChunked_Answers413()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        byte[] body = BodyOfSize(65_537);

        // The content wraps a stream it cannot measure, and the check below shows it has no length, so the request
        // carries no Content-Length and asks for chunked transfer instead.
        Stream stream = PipeReader.Create(new ReadOnlySequence<byte>(body)).AsStream();
        using StreamContent content = new(stream);
        content.Headers.ContentType = new MediaTypeHeaderValue(RequestBody.JsonMediaType);
        Assert.Null(content.Headers.ContentLength);
        using HttpRequestMessage request = new(HttpMethod.Post, "/jobs") { Content = content };
        request.Headers.TransferEncodingChunked = true;

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    // Proves the limit the API sets is 65,536 bytes.
    [Fact]
    public void ApiLimits_MaxRequestBodyBytes_Is65536()
    {
        Assert.Equal(65_536L, ApiLimits.MaxRequestBodyBytes);
    }

    // A body {"prompt":"..."} of the given size in bytes, whose prompt is the marker word followed by the letter a.
    private static byte[] BodyOfSize(int size)
    {
        int promptLength = size - EnvelopeBytes;
        string prompt = RequestBody.Marker + new string('a', promptLength - RequestBody.Marker.Length);
        return Encoding.UTF8.GetBytes("{\"prompt\":\"" + prompt + "\"}");
    }
}
