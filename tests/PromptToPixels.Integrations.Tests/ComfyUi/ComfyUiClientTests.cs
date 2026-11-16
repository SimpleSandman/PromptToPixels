using System.Net;
using System.Text.Json.Nodes;

using PromptToPixels.Integrations.ComfyUi;

using Xunit;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// Tests ComfyUiClient against a fake message handler that replays captured ComfyUI responses and records each
/// request. Nothing here opens a socket.
/// </summary>
/// <remarks>
/// Interview angle: testing an HTTP client at the handler seam. The client takes a plain HttpClient, so a fake
/// HttpMessageHandler sees exactly the method, URI, and body that would go on the wire, and answers with real
/// captured bodies. That covers request shape, status handling (200, 400, other codes), and the polling loop
/// without a mocking library, a server, or an interface that exists only for tests.
/// </remarks>
public class ComfyUiClientTests
{
    // The prompt id in prompt.accepted.json, and the key of the entry in history.completed.json.
    private const string CapturedPromptId = "81e2c3ea-7502-46f9-81a9-df48169e4abe";

    // The rejection line built from prompt.failed_validation.json.
    private const string FailedValidationLine =
        "90:76 (KSampler): Value not in list: sampler_name: 'no_such_sampler_for_capture' not in (list of length 45)";

    // A workflow for tests where only the response matters. An empty object passes the client's own check.
    private const string EmptyWorkflow = "{}";

    // A hand-written finished-but-failed entry for prompt "p1". No capture of a failed job exists (see the README).
    private const string FailedEntryJson = """{"p1":{"status":{"status_str":"error","completed":false},"outputs":{}}}""";

    // The fake address every test client points at. The fake handler answers everything, so nothing resolves it.
    private static readonly Uri BaseAddress = new("http://comfy.test/");

    // Long enough that a test about polling can't hit it on a slow machine.
    private static readonly TimeSpan GenerousTimeout = TimeSpan.FromSeconds(10);

    // Reads a saved fixture by file name. The test csproj copies Fixtures\** next to the test binary.
    private static string ReadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
    }

    // Reads the committed workflow graph. The Integrations csproj copies ComfyUi\Workflows\** to its output, and the
    // project reference brings it next to the test binary.
    private static string ReadWorkflow()
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ComfyUi", "Workflows", "text-to-image.json"));
    }

    // An HttpClient over the fake handler, with the BaseAddress a caller would set. Disposing it disposes the handler.
    private static HttpClient CreateHttpClient(FakeHttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = BaseAddress };
    }

    // Proves a null HttpClient fails at construction, naming the parameter, rather than with a
    // NullReferenceException on the first request.
    [Fact]
    public void Constructor_NullHttpClient_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("httpClient", () => new ComfyUiClient(null!));
    }

    // Proves an accepted workflow is sent as one POST to /prompt whose body is {"prompt": <workflow>} (compared as
    // JSON, so formatting doesn't matter), and that the id from the captured 200 body is returned.
    [Fact]
    public async Task SubmitPromptAsync_Accepted_PostsWorkflowAndReturnsId()
    {
        string workflow = ReadWorkflow();
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("prompt.accepted.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        string promptId = await new ComfyUiClient(httpClient).SubmitPromptAsync(workflow, TestContext.Current.CancellationToken);

        Assert.Equal(CapturedPromptId, promptId);
        FakeHttpMessageHandler.RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://comfy.test/prompt", request.Uri?.AbsoluteUri);
        JsonObject expectedBody = new() { ["prompt"] = JsonNode.Parse(workflow) };
        Assert.True(JsonNode.DeepEquals(expectedBody, JsonNode.Parse(request.Body!)), "The body is not {\"prompt\": <workflow>}.");
    }

    // Proves a number too large for a double (2^64 - 1) is sent digit for digit. Rounded through a double it would
    // become 18446744073709551616 or an exponent form, and ComfyUI would get a different value than the workflow had.
    [Fact]
    public async Task SubmitPromptAsync_LargeNumber_KeepsEveryDigit()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("prompt.accepted.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        await new ComfyUiClient(httpClient).SubmitPromptAsync(
            """{"1":{"inputs":{"seed":18446744073709551615}}}""",
            TestContext.Current.CancellationToken);

        Assert.Contains("18446744073709551615", Assert.Single(handler.Requests).Body);
    }

    // Proves an HTTP 400 becomes ComfyUiPromptRejectedException carrying the parsed captured rejection, with a
    // message that holds the type, the message, and the node error line.
    [Fact]
    public async Task SubmitPromptAsync_Http400_ThrowsPromptRejectedException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.BadRequest, ReadFixture("prompt.failed_validation.json"));
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        ComfyUiPromptRejectedException ex = await Assert.ThrowsAsync<ComfyUiPromptRejectedException>(
            () => client.SubmitPromptAsync(EmptyWorkflow, TestContext.Current.CancellationToken));

        Assert.Equal("prompt_outputs_failed_validation", ex.Rejection.ErrorType);
        Assert.Equal("Prompt outputs failed validation", ex.Rejection.Message);
        Assert.Equal(FailedValidationLine, Assert.Single(ex.Rejection.NodeErrors));
        Assert.Equal(
            "ComfyUI rejected the prompt (prompt_outputs_failed_validation): Prompt outputs failed validation\n" + FailedValidationLine,
            ex.Message);
    }

    // Proves a status other than 200 or 400 is an HttpRequestException carrying the status code, so a server error
    // is never mistaken for a rejected workflow.
    [Fact]
    public async Task SubmitPromptAsync_Http500_ThrowsHttpRequestException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.InternalServerError, "");
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SubmitPromptAsync(EmptyWorkflow, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Equal("ComfyUI POST /prompt answered HTTP 500 (InternalServerError).", ex.Message);
    }

    // Proves a workflow that is valid JSON but not an object, or not valid JSON at all, is an ArgumentException
    // naming the parameter, and that no request is sent. ComfyUI would only reject it after a round trip.
    [Theory]
    [InlineData("[]")]
    [InlineData("{not json")]
    public async Task SubmitPromptAsync_WorkflowNotJsonObject_ThrowsArgumentExceptionAndSendsNothing(string workflowJson)
    {
        FakeHttpMessageHandler handler = new();
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        await Assert.ThrowsAsync<ArgumentException>(
            "workflowJson",
            () => client.SubmitPromptAsync(workflowJson, TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    // Proves a null workflow is an ArgumentNullException naming the parameter, and that no request is sent.
    [Fact]
    public async Task SubmitPromptAsync_NullWorkflow_ThrowsArgumentNullExceptionAndSendsNothing()
    {
        FakeHttpMessageHandler handler = new();
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        await Assert.ThrowsAsync<ArgumentNullException>(
            "workflowJson",
            () => client.SubmitPromptAsync(null!, TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    // Proves a history lookup is one GET to /history/<id>, and that the captured pending answer (an empty object)
    // comes back as null.
    [Fact]
    public async Task GetHistoryAsync_Pending_GetsHistoryAndReturnsNull()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("history.pending.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        HistoryEntry? entry = await new ComfyUiClient(httpClient).GetHistoryAsync(CapturedPromptId, TestContext.Current.CancellationToken);

        Assert.Null(entry);
        FakeHttpMessageHandler.RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("http://comfy.test/history/" + CapturedPromptId, request.Uri?.AbsoluteUri);
    }

    // Proves the captured completed answer comes back as the parsed, successful entry with its saved image.
    [Fact]
    public async Task GetHistoryAsync_Completed_ReturnsEntry()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("history.completed.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        HistoryEntry? entry = await new ComfyUiClient(httpClient).GetHistoryAsync(CapturedPromptId, TestContext.Current.CancellationToken);

        Assert.NotNull(entry);
        Assert.Equal(CapturedPromptId, entry.PromptId);
        Assert.True(entry.Succeeded);
        Assert.Equal(new OutputImage("46", "prompt-to-pixels_00002_.png", "prompt-to-pixels", "output"), Assert.Single(entry.Images));
    }

    // Proves a status other than 200 is an HttpRequestException carrying the status code, not a parse of the error
    // body.
    [Fact]
    public async Task GetHistoryAsync_Http500_ThrowsHttpRequestException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.InternalServerError, "");
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetHistoryAsync(CapturedPromptId, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Equal("ComfyUI GET /history answered HTTP 500 (InternalServerError).", ex.Message);
    }

    // Proves the prompt id is escaped into a single path segment: the space becomes %20 and the "/" becomes %2F, so
    // an id can never point the request at another path.
    [Fact]
    public async Task GetHistoryAsync_IdWithReservedCharacters_IsEscaped()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, "{}");
        using HttpClient httpClient = CreateHttpClient(handler);

        await new ComfyUiClient(httpClient).GetHistoryAsync("a b/c", TestContext.Current.CancellationToken);

        Assert.Equal("http://comfy.test/history/a%20b%2Fc", Assert.Single(handler.Requests).Uri?.AbsoluteUri);
    }

    // Proves an empty prompt id is an ArgumentException naming the parameter, and that no request is sent. Sent
    // as-is it would become GET /history/, which returns every job ComfyUI remembers.
    [Fact]
    public async Task GetHistoryAsync_EmptyId_ThrowsArgumentExceptionAndSendsNothing()
    {
        FakeHttpMessageHandler handler = new();
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        await Assert.ThrowsAsync<ArgumentException>(
            "promptId",
            () => client.GetHistoryAsync("", TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    // Proves the wait keeps polling while there is no entry and returns the entry once it succeeds, after exactly
    // three requests to the same history URI. This is the test that shows polling repeats.
    [Fact]
    public async Task WaitForCompletionAsync_PendingPendingCompleted_ReturnsEntryAfterThreeRequests()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("history.pending.json"));
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("history.pending.json"));
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("history.completed.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        HistoryEntry entry = await new ComfyUiClient(httpClient).WaitForCompletionAsync(
            CapturedPromptId, TimeSpan.FromMilliseconds(1), GenerousTimeout, TestContext.Current.CancellationToken);

        Assert.Equal(CapturedPromptId, entry.PromptId);
        Assert.True(entry.Succeeded);
        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("http://comfy.test/history/" + CapturedPromptId, request.Uri?.AbsoluteUri);
        });
    }

    // Proves an entry that exists but did not succeed throws ComfyUiExecutionFailedException with the entry and an
    // exact message, after one request. An entry is final, so waiting longer could not change the outcome.
    [Fact]
    public async Task WaitForCompletionAsync_UnsuccessfulEntry_ThrowsExecutionFailedException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, FailedEntryJson);
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        ComfyUiExecutionFailedException ex = await Assert.ThrowsAsync<ComfyUiExecutionFailedException>(
            () => client.WaitForCompletionAsync("p1", TimeSpan.FromMilliseconds(1), GenerousTimeout, TestContext.Current.CancellationToken));

        Assert.Equal("p1", ex.Entry.PromptId);
        Assert.False(ex.Entry.Completed);
        Assert.Equal("error", ex.Entry.StatusText);
        Assert.Equal("ComfyUI prompt p1 did not succeed: status_str \"error\", completed false.", ex.Message);
        Assert.Single(handler.Requests);
    }

    // Proves a job that never gets an entry ends in a TimeoutException naming the prompt id and the timeout. The
    // number of polls that fit in 30 ms depends on timing, so only "at least one request" is asserted; the
    // pending-pending-completed test proves polling repeats. 1000 pending answers are queued so the handler can't
    // run out first.
    [Fact]
    public async Task WaitForCompletionAsync_NeverCompletes_ThrowsTimeoutException()
    {
        FakeHttpMessageHandler handler = new();
        for (int i = 0; i < 1000; i++)
        {
            handler.Enqueue(HttpStatusCode.OK, "{}");
        }

        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        TimeoutException ex = await Assert.ThrowsAsync<TimeoutException>(
            () => client.WaitForCompletionAsync("p1", TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(30), TestContext.Current.CancellationToken));

        Assert.Equal("ComfyUI prompt p1 did not finish within 00:00:00.0300000.", ex.Message);
        Assert.NotEmpty(handler.Requests);
    }

    // Proves a token that is already cancelled throws exactly OperationCanceledException and sends nothing.
    [Fact]
    public async Task WaitForCompletionAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        FakeHttpMessageHandler handler = new();
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => client.WaitForCompletionAsync("p1", TimeSpan.FromMilliseconds(1), GenerousTimeout, cancellation.Token));

        Assert.Empty(handler.Requests);
    }

    // Proves a zero poll interval and a zero timeout are each rejected, naming the parameter, before any request. A
    // zero interval would poll in a tight loop, and a zero timeout could not wait at all.
    [Theory]
    [InlineData(0, 1000, "pollInterval")]
    [InlineData(1, 0, "timeout")]
    public async Task WaitForCompletionAsync_ZeroDuration_ThrowsArgumentOutOfRangeException(int pollIntervalMs, int timeoutMs, string expectedParameter)
    {
        FakeHttpMessageHandler handler = new();
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            expectedParameter,
            () => client.WaitForCompletionAsync(
                "p1", TimeSpan.FromMilliseconds(pollIntervalMs), TimeSpan.FromMilliseconds(timeoutMs), TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    // Proves FreeAsync sends one POST to /free asking to unload models and free memory (compared as JSON), and that
    // the empty 200 body ComfyUI really sends is accepted.
    [Fact]
    public async Task FreeAsync_PostsUnloadAndFreeMemory()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, "");
        using HttpClient httpClient = CreateHttpClient(handler);

        await new ComfyUiClient(httpClient).FreeAsync(TestContext.Current.CancellationToken);

        FakeHttpMessageHandler.RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://comfy.test/free", request.Uri?.AbsoluteUri);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse("""{"unload_models": true, "free_memory": true}"""), JsonNode.Parse(request.Body!)),
            "The body is not {\"unload_models\": true, \"free_memory\": true}.");
    }

    // Proves a failed /free is an HttpRequestException carrying the status code, so a caller can't assume the GPU
    // was cleared when it wasn't.
    [Fact]
    public async Task FreeAsync_Http500_ThrowsHttpRequestException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.InternalServerError, "");
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.FreeAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Equal("ComfyUI POST /free answered HTTP 500 (InternalServerError).", ex.Message);
    }

    // Proves /free accepts any success code, not only 200: HTTP 204 No Content passes. This is the one call whose
    // body is never read, so there is no reason to demand 200 exactly.
    [Fact]
    public async Task FreeAsync_Http204_IsAccepted()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.NoContent, "");
        using HttpClient httpClient = CreateHttpClient(handler);

        await new ComfyUiClient(httpClient).FreeAsync(TestContext.Current.CancellationToken);

        Assert.Single(handler.Requests);
    }

    // Proves GetSystemStatsAsync is one GET to /system_stats and hands the body to SystemStatsParser, using the full
    // captured response.
    [Fact]
    public async Task GetSystemStatsAsync_FullFixture_GetsSystemStatsAndParses()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.OK, ReadFixture("system_stats.full.json"));
        using HttpClient httpClient = CreateHttpClient(handler);

        SystemStats stats = await new ComfyUiClient(httpClient).GetSystemStatsAsync(TestContext.Current.CancellationToken);

        FakeHttpMessageHandler.RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("http://comfy.test/system_stats", request.Uri?.AbsoluteUri);
        Assert.Equal("0.44.2", stats.ComfyUiVersion);
        Assert.Equal("2.12.0+rocm7.14.0", stats.PyTorchVersion);
        GpuDevice device = Assert.Single(stats.Devices);
        Assert.Equal("cuda:0 AMD Radeon RX 9070 XT : native", device.Name);
        Assert.Equal(17_095_983_104L, device.VramTotalBytes);
        Assert.Equal(16_920_805_376L, device.VramFreeBytes);
    }

    // Proves a status other than 200 from /system_stats is an HttpRequestException carrying the status code.
    [Fact]
    public async Task GetSystemStatsAsync_Http500_ThrowsHttpRequestException()
    {
        FakeHttpMessageHandler handler = new();
        handler.Enqueue(HttpStatusCode.InternalServerError, "");
        using HttpClient httpClient = CreateHttpClient(handler);
        ComfyUiClient client = new(httpClient);

        HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetSystemStatsAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.Equal("ComfyUI GET /system_stats answered HTTP 500 (InternalServerError).", ex.Message);
    }
}
