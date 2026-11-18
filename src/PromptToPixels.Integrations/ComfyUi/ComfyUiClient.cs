using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Talks to ComfyUI's HTTP API: submits a workflow, polls its history until it finishes, frees GPU memory, and reads
/// system stats.
/// </summary>
/// <remarks>
/// The caller owns the <see cref="HttpClient"/>: it sets <see cref="HttpClient.BaseAddress"/> to the ComfyUI server
/// and decides its lifetime (for example through IHttpClientFactory). This class only sends relative URIs and never
/// disposes it. Response bodies go to the string parsers (<see cref="PromptResponseParser"/>,
/// <see cref="HistoryParser"/>, <see cref="SystemStatsParser"/>), so all JSON handling is tested without HTTP, and
/// this class is tested with a fake message handler. It implements <see cref="IComfyUiClient"/>, the test seam for code
/// that calls it.
/// </remarks>
public sealed class ComfyUiClient : IComfyUiClient
{
    // Relative URIs, resolved against the caller's BaseAddress. Built once because they never change.
    private static readonly Uri PromptUri = new("prompt", UriKind.Relative);
    private static readonly Uri FreeUri = new("free", UriKind.Relative);
    private static readonly Uri SystemStatsUri = new("system_stats", UriKind.Relative);

    // Unload every model and free cached memory, so the next measurement starts from an empty GPU.
    private const string FreeBody = """{"unload_models":true,"free_memory":true}""";

    private readonly HttpClient _httpClient;

    /// <summary>Creates a client that sends its requests through <paramref name="httpClient"/>.</summary>
    /// <param name="httpClient">A client whose <see cref="HttpClient.BaseAddress"/> points at ComfyUI. The caller keeps ownership.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is null.</exception>
    public ComfyUiClient(HttpClient httpClient)
    {
        // Fail here, at construction, rather than with a NullReferenceException on the first request.
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    /// <summary>Queues an API-format workflow with POST /prompt and returns its prompt id.</summary>
    /// <param name="workflowJson">The workflow graph: a JSON object that maps node ids to nodes.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The prompt id ComfyUI assigned, for <see cref="GetHistoryAsync"/> and <see cref="WaitForCompletionAsync"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workflowJson"/> is null. No request is sent.</exception>
    /// <exception cref="ArgumentException"><paramref name="workflowJson"/> is not valid JSON or not a JSON object. No request is sent.</exception>
    /// <exception cref="ComfyUiPromptRejectedException">ComfyUI answered HTTP 400: it refused the workflow and queued nothing.</exception>
    /// <exception cref="HttpRequestException">ComfyUI answered any status other than 200 or 400.</exception>
    /// <exception cref="FormatException">The response body could not be parsed.</exception>
    public async Task<string> SubmitPromptAsync(string workflowJson, CancellationToken ct)
    {
        // Built before any I/O, so a bad workflow never reaches the server.
        string body = BuildPromptBody(workflowJson);

        using StringContent content = new(body, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await _httpClient.PostAsync(PromptUri, content, ct).ConfigureAwait(false);

        // 400 is ComfyUI's validation answer, with a body that says which node and input were wrong. It gets its own
        // exception type so callers can tell "your graph is wrong" from "the server is broken".
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            string errorJson = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new ComfyUiPromptRejectedException(PromptResponseParser.ParseRejection(errorJson));
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw UnexpectedStatus(response, "POST /prompt");
        }

        string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return PromptResponseParser.ParseAccepted(json);
    }

    /// <summary>Reads the history entry for one prompt with GET /history/{prompt_id}.</summary>
    /// <param name="promptId">The id <see cref="SubmitPromptAsync"/> returned. It is escaped into the URI.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The entry, or null while the job is still queued or running (ComfyUI returns an empty object until then).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="promptId"/> is null. No request is sent.</exception>
    /// <exception cref="ArgumentException"><paramref name="promptId"/> is empty. No request is sent.</exception>
    /// <exception cref="HttpRequestException">ComfyUI answered a status other than 200.</exception>
    /// <exception cref="FormatException">The response body could not be parsed.</exception>
    public async Task<HistoryEntry?> GetHistoryAsync(string promptId, CancellationToken ct)
    {
        // An empty id would turn the request into GET /history/, which returns every job ComfyUI remembers, only for
        // the parser to reject the id afterwards. Checking first sends nothing.
        ArgumentException.ThrowIfNullOrEmpty(promptId);

        // EscapeDataString also escapes "/", so an id can never add a path segment.
        Uri uri = new("history/" + Uri.EscapeDataString(promptId), UriKind.Relative);
        using HttpResponseMessage response = await _httpClient.GetAsync(uri, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw UnexpectedStatus(response, "GET /history");
        }

        string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return HistoryParser.Parse(json, promptId);
    }

    /// <summary>
    /// Polls <see cref="GetHistoryAsync"/> until the prompt has a history entry, and returns it if it succeeded.
    /// </summary>
    /// <remarks>
    /// The first poll happens at once. After a poll with no entry, the elapsed time is checked against
    /// <paramref name="timeout"/>, and if time is left the method waits a full <paramref name="pollInterval"/>
    /// before polling again. So the whole wait can pass <paramref name="timeout"/> by up to one interval plus one
    /// request.
    /// </remarks>
    /// <param name="promptId">The id <see cref="SubmitPromptAsync"/> returned.</param>
    /// <param name="pollInterval">How long to wait between polls. Must be greater than zero.</param>
    /// <param name="timeout">How long to keep polling while there is no entry. Must be greater than zero.</param>
    /// <param name="ct">Cancels the wait, including a delay in progress.</param>
    /// <returns>The entry, whose <see cref="HistoryEntry.Succeeded"/> is true.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pollInterval"/> or <paramref name="timeout"/> is zero or negative.</exception>
    /// <exception cref="ComfyUiExecutionFailedException">The entry exists but did not succeed.</exception>
    /// <exception cref="TimeoutException">No entry appeared within <paramref name="timeout"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public async Task<HistoryEntry> WaitForCompletionAsync(string promptId, TimeSpan pollInterval, TimeSpan timeout, CancellationToken ct)
    {
        // A zero interval would poll in a tight loop, and a zero timeout could never wait for anything.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(pollInterval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            // Checked before each poll, so a token that is already cancelled sends nothing and throws exactly
            // OperationCanceledException.
            ct.ThrowIfCancellationRequested();

            HistoryEntry? entry = await GetHistoryAsync(promptId, ct).ConfigureAwait(false);
            if (entry is not null)
            {
                // An entry only appears once ComfyUI is done with the job, so an unsuccessful one is final.
                return entry.Succeeded ? entry : throw new ComfyUiExecutionFailedException(entry);
            }

            if (Stopwatch.GetElapsedTime(start) >= timeout)
            {
                throw new TimeoutException($"ComfyUI prompt {promptId} did not finish within {timeout}.");
            }

            await Task.Delay(pollInterval, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Asks ComfyUI to unload all models and free cached memory, with POST /free.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">ComfyUI answered a status outside 200-299.</exception>
    public async Task FreeAsync(CancellationToken ct)
    {
        using StringContent content = new(FreeBody, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await _httpClient.PostAsync(FreeUri, content, ct).ConfigureAwait(false);

        // Any success code is accepted, and the body is not read: ComfyUI answers 200 with an empty body, and there is
        // nothing in it to check.
        if (!response.IsSuccessStatusCode)
        {
            throw UnexpectedStatus(response, "POST /free");
        }
    }

    /// <summary>Reads ComfyUI's versions and GPU devices with GET /system_stats.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">ComfyUI answered a status other than 200.</exception>
    /// <exception cref="FormatException">The response body could not be parsed.</exception>
    public async Task<SystemStats> GetSystemStatsAsync(CancellationToken ct)
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(SystemStatsUri, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw UnexpectedStatus(response, "GET /system_stats");
        }

        string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return SystemStatsParser.Parse(json);
    }

    // Wraps the workflow as {"prompt": <workflow>}. JsonNode keeps the raw text of each number it parsed, so a seed too
    // large for a double is written back digit for digit rather than rounded.
    private static string BuildPromptBody(string workflowJson)
    {
        ArgumentNullException.ThrowIfNull(workflowJson);

        JsonNode? workflow;
        try
        {
            workflow = JsonNode.Parse(workflowJson);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("The workflow is not valid JSON.", nameof(workflowJson), ex);
        }

        if (workflow is not JsonObject)
        {
            throw new ArgumentException("The workflow is not a JSON object of node ids to nodes.", nameof(workflowJson));
        }

        return new JsonObject { ["prompt"] = workflow }.ToJsonString();
    }

    // An HttpRequestException that carries the status code, so callers can branch on StatusCode without parsing the
    // message. The message names the endpoint, because one caller makes several kinds of request.
    private static HttpRequestException UnexpectedStatus(HttpResponseMessage response, string endpoint)
    {
        return new HttpRequestException(
            $"ComfyUI {endpoint} answered HTTP {(int)response.StatusCode} ({response.StatusCode}).",
            inner: null,
            statusCode: response.StatusCode);
    }
}
