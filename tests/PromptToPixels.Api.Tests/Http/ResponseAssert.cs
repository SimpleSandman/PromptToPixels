using System.Net;
using System.Text.Json;

using Xunit;

namespace PromptToPixels.Api.Tests.Http;

/// <summary>Checks a problem details response: its status, its media type, its <c>status</c> member, and an absent text.</summary>
/// <remarks>
/// Many rows check an error body the framework writes. Its wording is never asserted, only these four things, so one
/// helper holds them, and <c>ResponseAssertTests</c> shows that each check can fail.
/// </remarks>
public static class ResponseAssert
{
    /// <summary>The media type of a problem details body.</summary>
    public const string ProblemMediaType = "application/problem+json";

    /// <summary>
    /// Asserts the status code, the media type <see cref="ProblemMediaType"/>, a <c>status</c> member equal to the status
    /// code, and, when given, that the body does not hold a text.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="expectedStatus">The expected status code.</param>
    /// <param name="absentText">A text the body must not hold, compared ordinally, or null for no such check.</param>
    /// <returns>The parsed body, for further checks.</returns>
    public static async Task<JsonElement> ProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string? absentText = null)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal(ProblemMediaType, response.Content.Headers.ContentType?.MediaType);

        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        if (absentText is not null)
        {
            Assert.DoesNotContain(absentText, body, StringComparison.Ordinal);
        }

        using JsonDocument document = JsonDocument.Parse(body);
        JsonElement root = document.RootElement;
        bool hasStatus = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("status", out _);
        Assert.True(hasStatus, "The problem details body has no status member.");
        Assert.Equal((int)expectedStatus, root.GetProperty("status").GetInt32());

        return root.Clone();
    }
}
