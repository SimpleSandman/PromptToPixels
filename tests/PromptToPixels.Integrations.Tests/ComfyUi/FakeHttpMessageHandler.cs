using System.Net;
using System.Text;

namespace PromptToPixels.Integrations.Tests.ComfyUi;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers from a queue of canned responses and records every request, so
/// <see cref="Integrations.ComfyUi.ComfyUiClient"/> can be tested without a network or a running ComfyUI.
/// </summary>
/// <remarks>
/// Responses are returned in the order they were queued. A request with nothing left in the queue throws, so a client
/// that sends more requests than a test expects fails loudly instead of getting a made-up answer.
/// </remarks>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>One request as the client sent it.</summary>
    /// <param name="Method">The HTTP method.</param>
    /// <param name="Uri">The absolute request URI, after HttpClient resolved it against its BaseAddress.</param>
    /// <param name="Body">The request body as text, or null when the request had no body.</param>
    public sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Body);

    /// <summary>Every request received so far, in order.</summary>
    public IReadOnlyList<RecordedRequest> Requests => _requests;

    /// <summary>Queues a response with the given status and JSON body text (empty for no body).</summary>
    public void Enqueue(HttpStatusCode status, string body)
    {
        _responses.Enqueue((status, body));
    }

    // Records the request before answering, and reads the body here because HttpClient may dispose the request
    // content once the call returns. A fresh response is built for each request, since the client disposes it.
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Add(new RecordedRequest(request.Method, request.RequestUri, body));

        if (!_responses.TryDequeue(out (HttpStatusCode Status, string Body) next))
        {
            throw new InvalidOperationException($"No queued response left for {request.Method} {request.RequestUri}.");
        }

        return new HttpResponseMessage(next.Status)
        {
            Content = new StringContent(next.Body, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        };
    }
}
