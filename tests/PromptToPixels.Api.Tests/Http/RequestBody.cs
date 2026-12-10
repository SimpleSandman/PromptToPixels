using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

using PromptToPixels.TestSupport.Jobs;

namespace PromptToPixels.Api.Tests.Http;

/// <summary>Builds request bodies as bytes, with exactly the content type a test asks for.</summary>
/// <remarks>
/// Bodies are sent as bytes, so the test decides every byte and every header: the JSON text is not reformatted, a body
/// can hold bytes that are not valid UTF-8, and the content type has no charset unless the test adds one.
/// </remarks>
public static class RequestBody
{
    /// <summary>The JSON media type, with no charset.</summary>
    public const string JsonMediaType = "application/json";

    /// <summary>
    /// A word that the tests put inside a prompt, so that a check can show the client's text did not come back. Its
    /// letters make it unlikely to appear in a generated body by chance.
    /// </summary>
    public const string Marker = "quillwort";

    /// <summary>An ordinary prompt with the marker word at its end.</summary>
    public const string MarkedPrompt = JobTestData.Prompt + " " + Marker;

    /// <summary>JSON text as UTF-8 bytes, with the content type <see cref="JsonMediaType"/>.</summary>
    /// <param name="jsonText">The body, sent exactly as written.</param>
    /// <returns>The content.</returns>
    public static ByteArrayContent Json(string jsonText)
    {
        return Bytes(Encoding.UTF8.GetBytes(jsonText), JsonMediaType);
    }

    /// <summary>The given bytes, with the given content type, or with no content type header for null.</summary>
    /// <param name="bytes">The body.</param>
    /// <param name="mediaType">The media type, or null for no content type header.</param>
    /// <returns>The content.</returns>
    public static ByteArrayContent Bytes(byte[] bytes, string? mediaType)
    {
        ByteArrayContent content = new(bytes);
        if (mediaType is not null)
        {
            content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        }

        return content;
    }

    /// <summary>A text as a JSON string literal, quotes included, with every special character escaped.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The JSON string literal.</returns>
    public static string JsonString(string value)
    {
        return JsonSerializer.Serialize(value);
    }

    /// <summary>The JSON text of a body that holds only the member <c>prompt</c>.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <returns>The JSON text.</returns>
    public static string PromptOnly(string prompt)
    {
        return "{\"prompt\":" + JsonString(prompt) + "}";
    }
}
