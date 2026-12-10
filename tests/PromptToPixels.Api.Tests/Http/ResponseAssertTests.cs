using System.Net;
using System.Text;

using Xunit;
using Xunit.Sdk;

namespace PromptToPixels.Api.Tests.Http;

/// <summary>
/// Tests ResponseAssert.ProblemAsync on responses built in the test, with no host: it passes for a matching response and
/// fails for each kind of mismatch.
/// </summary>
/// <remarks>
/// Interview angle: testing the test helper. Many HTTP rows rest on this one assertion, so each of its four checks is
/// shown to fail on its own, with an exception of xUnit's assertion family, and the whole is shown to pass when
/// everything matches. A helper that could never fail would make those rows prove nothing.
/// </remarks>
public class ResponseAssertTests
{
    // Proves a response with the expected status, the problem media type, an equal status member, and no marker passes.
    [Fact]
    public async Task ProblemAsync_AllAsExpected_ThrowsNothing()
    {
        using HttpResponseMessage response = Response(HttpStatusCode.BadRequest, ResponseAssert.ProblemMediaType, "{\"status\":400}");

        Exception? recorded = await Record.ExceptionAsync(
            () => ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, RequestBody.Marker));

        Assert.Null(recorded);
    }

    // Proves each single mismatch fails with an xUnit assertion exception: another status code, another media type,
    // another status member, and a body that holds the marker.
    [Theory]
    [InlineData("OtherStatusCode")]
    [InlineData("OtherMediaType")]
    [InlineData("OtherStatusMember")]
    [InlineData("BodyHoldsMarker")]
    public async Task ProblemAsync_OneMismatch_Throws(string caseName)
    {
        using HttpResponseMessage response = caseName switch
        {
            "OtherStatusCode" => Response(HttpStatusCode.NotFound, ResponseAssert.ProblemMediaType, "{\"status\":400}"),
            "OtherMediaType" => Response(HttpStatusCode.BadRequest, "application/json", "{\"status\":400}"),
            "OtherStatusMember" => Response(HttpStatusCode.BadRequest, ResponseAssert.ProblemMediaType, "{\"status\":404}"),
            "BodyHoldsMarker" => Response(
                HttpStatusCode.BadRequest,
                ResponseAssert.ProblemMediaType,
                "{\"status\":400,\"detail\":\"" + RequestBody.Marker + "\"}"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        await Assert.ThrowsAnyAsync<XunitException>(
            () => ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, RequestBody.Marker));
    }

    // A response with the given status, media type, and UTF-8 body.
    private static HttpResponseMessage Response(HttpStatusCode status, string mediaType, string body)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
    }
}
