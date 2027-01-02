using System.Net;
using System.Net.Http.Headers;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests what a request gets whose token is missing, is refused, or is valid, in memory, in Development and in Production:
/// the 401, its <c>WWW-Authenticate</c> header, its body, and that nothing was stored.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: a refusal is only worth something beside the case that gets through. Every refused token here differs
/// from a valid one in one way, and the same test class shows that a token minted in the same way, without that flaw,
/// reaches the handler. Otherwise an API that refused everybody would pass.
/// </para>
/// <para>
/// The header is read through <c>response.Headers.NonValidated</c>, the view that neither parses nor validates a value when
/// it is read. The text that the framework writes after <c>error="invalid_token"</c> is not asserted.
/// </para>
/// <para>
/// The last test is an observation row: no page that was read gives the body of this 401 when the client's Accept header
/// excludes JSON. It pins what was seen. Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16, not documented.
/// </para>
/// </remarks>
public class TokenAnswerTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // The header of a 401.
    private const string ChallengeHeader = "WWW-Authenticate";

    // Proves a request with no token, on each of the three routes, answers 401 with a problem details body, exactly one
    // challenge that is the bare word Bearer, and an unchanged job count.
    [Theory]
    [InlineData("Development", "PostJob")]
    [InlineData("Production", "PostJob")]
    [InlineData("Development", "GetJob")]
    [InlineData("Production", "GetJob")]
    [InlineData("Development", "GetArtifacts")]
    [InlineData("Production", "GetArtifacts")]
    public async Task Request_NoToken_Answers401WithBareBearer(string environmentName, string route)
    {
        using HttpClient client = Client(environmentName, authorization: null);
        int before = await fixture.CountJobsAsync(environmentName);

        using HttpResponseMessage response = await SendAsync(client, route);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", Assert.Single(Challenges(response)));
        Assert.Equal(before, await fixture.CountJobsAsync(environmentName));
    }

    // Proves an Authorization header of another scheme answers like no token at all, so bearer is the only scheme.
    [Fact]
    public async Task Request_OtherAuthorizationScheme_Answers401WithBareBearer()
    {
        using HttpClient client = Client(Environments.Development, new AuthenticationHeaderValue("Basic", "AAAA"));

        using HttpResponseMessage response = await SendAsync(client, "GetJob");

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", Assert.Single(Challenges(response)));
    }

    // Proves each token with one flaw answers 401: an expired one, one for another audience, one from another issuer, one
    // signed with a key that is not in the metadata document, one with no signature, and a text that is no token. The one
    // challenge says invalid_token, and the body repeats neither the wrong audience nor the wrong issuer.
    [Theory]
    [InlineData("Development", "Expired")]
    [InlineData("Production", "Expired")]
    [InlineData("Development", "WrongAudience")]
    [InlineData("Production", "WrongAudience")]
    [InlineData("Development", "WrongIssuer")]
    [InlineData("Production", "WrongIssuer")]
    [InlineData("Development", "UnknownKey")]
    [InlineData("Production", "UnknownKey")]
    [InlineData("Development", "Unsigned")]
    [InlineData("Production", "Unsigned")]
    [InlineData("Development", "NotAToken")]
    [InlineData("Production", "NotAToken")]
    public async Task Request_RefusedToken_Answers401WithInvalidToken(string environmentName, string tokenCase)
    {
        using HttpClient client = Client(environmentName, Bearer(RefusedToken(tokenCase)));

        using HttpResponseMessage response = await SendAsync(client, "GetJob");

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.Unauthorized, TestTokens.Marker);
        string challenge = Assert.Single(Challenges(response));
        Assert.StartsWith("Bearer error=\"invalid_token\"", challenge, StringComparison.Ordinal);
    }

    // Proves a valid token reaches the handler, which answers 404 for an id that no job has. The token is minted here and
    // replaces the one the factory put on the client, so the refusals above are about the flaw of each token.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Get_ValidTokenUnknownId_Answers404(string environmentName)
    {
        using HttpClient client = Client(environmentName, Bearer(TestTokens.WithScope(TestTokens.BothScopes)));

        using HttpResponseMessage response = await SendAsync(client, "GetJob");

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    // Proves the token is checked before the body: a body that breaks the request rules answers 401 and not 400 when no
    // token came with it, and nothing is stored.
    [Fact]
    public async Task Post_InvalidBodyNoToken_Answers401AndStoresNothing()
    {
        using HttpClient client = Client(Environments.Development, authorization: null);
        int before = await fixture.CountJobsAsync(Environments.Development);
        using ByteArrayContent content = RequestBody.Json("{}");

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(before, await fixture.CountJobsAsync(Environments.Development));
    }

    // Proves the fallback policy covers what the three routes do not: with no token, a path that no route has and a known
    // path with a method it does not take answer 401. RoutingTests shows the 404 and the 405 that a valid token gets there.
    [Theory]
    [InlineData("/nothing-here")]
    [InlineData("/jobs")]
    public async Task Request_NoTokenOutsideRoutes_Answers401(string path)
    {
        using HttpClient client = Client(Environments.Development, authorization: null);

        using HttpResponseMessage response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Proves, as an observation, what a request with no token gets when its Accept header excludes JSON: the same 401 with
    // the same one challenge, and pins whether the body is empty: it was not, and its content type was text/plain. Its
    // wording is not asserted. Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16, not documented.
    [Fact]
    public async Task Request_NoTokenAcceptingTextOnly_Answers401()
    {
        using HttpClient client = Client(Environments.Development, authorization: null);
        using HttpRequestMessage request = new(HttpMethod.Get, "/jobs/" + Guid.NewGuid());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(Challenges(response)));
        Assert.NotEmpty(body);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
    }

    // A client of the environment's host with the given Authorization header in place of the default token, or with none.
    private HttpClient Client(string environmentName, AuthenticationHeaderValue? authorization)
    {
        HttpClient client = fixture.Host(environmentName).CreateClient();
        client.DefaultRequestHeaders.Authorization = authorization;
        return client;
    }

    // The Authorization header of a token.
    private static AuthenticationHeaderValue Bearer(string token)
    {
        return new AuthenticationHeaderValue("Bearer", token);
    }

    // The values of the challenge header, read through NonValidated, or none when the response has no such header.
    private static string[] Challenges(HttpResponseMessage response)
    {
        return response.Headers.NonValidated.TryGetValues(ChallengeHeader, out HeaderStringValues values)
            ? [.. values]
            : [];
    }

    // The token of a case. The case name stands in the test's name, and the token does not.
    private static string RefusedToken(string tokenCase)
    {
        return tokenCase switch
        {
            "Expired" => TestTokens.Expired(),
            "WrongAudience" => TestTokens.ForWrongAudience(),
            "WrongIssuer" => TestTokens.FromWrongIssuer(),
            "UnknownKey" => TestTokens.SignedWithUnknownKey(),
            "Unsigned" => TestTokens.Unsigned(),
            "NotAToken" => "not-a-token",
            _ => throw new ArgumentOutOfRangeException(nameof(tokenCase), tokenCase, "Unknown case."),
        };
    }

    // Sends the request of a route: a valid POST, or a GET of a job or of its artifacts with an id that no job has.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string route)
    {
        switch (route)
        {
            case "PostJob":
                using (ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt)))
                {
                    return await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
                }

            case "GetJob":
                return await client.GetAsync("/jobs/" + Guid.NewGuid(), TestContext.Current.CancellationToken);
            case "GetArtifacts":
                return await client.GetAsync("/jobs/" + Guid.NewGuid() + "/artifacts", TestContext.Current.CancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(route), route, "Unknown route.");
        }
    }
}
