using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;

using PromptToPixels.Api.Tests.Hosting;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests the claims that a validated token gives the API: in which form two scopes arrive, and that the subject keeps the
/// name it has in the token.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: the claims of a principal are not always the claims of the token, because a handler can rename them on
/// the way. The API turns that off, so the code can read the names that the token's specification gives.
/// </para>
/// <para>
/// The first test is an observation row: no page that was read says whether two scopes in one claim of the token arrive as
/// one claim or as two. The scope check gives the same answer for both, so the test only records which of them it is.
/// Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16 and Microsoft.AspNetCore.Authentication.JwtBearer
/// 10.0.15, not documented.
/// </para>
/// </remarks>
public class TokenClaimsTests(ClaimCaptureApiFixture fixture) : IClassFixture<ClaimCaptureApiFixture>
{
    // Proves, as an observation, that a token with two scopes in its scope claim gives the principal one claim of that
    // type, with the whole text as its value. Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16 and
    // Microsoft.AspNetCore.Authentication.JwtBearer 10.0.15, not documented.
    [Fact]
    public async Task ValidToken_ScopeClaim_ArrivesAsObserved()
    {
        IReadOnlyList<Claim> claims = await ClaimsOfAcceptedTokenAsync();

        string[] scopes = claims.Where(claim => claim.Type == "scope").Select(claim => claim.Value).ToArray();

        Assert.Equal(["jobs.read jobs.write"], scopes);
    }

    // Proves the subject arrives as a claim of the type sub with the token's value, and not under the long name that the
    // claim type NameIdentifier stands for.
    [Fact]
    public async Task ValidToken_SubClaim_KeepsItsName()
    {
        IReadOnlyList<Claim> claims = await ClaimsOfAcceptedTokenAsync();

        Claim subject = Assert.Single(claims, claim => claim.Type == "sub");
        Assert.Equal("test-user", subject.Value);
        Assert.DoesNotContain(claims, claim => claim.Type == ClaimTypes.NameIdentifier);
    }

    // Sends one request with a valid token that holds both scopes, checks that it reached the handler, and returns the
    // claims that the host's principal had.
    private async Task<IReadOnlyList<Claim>> ClaimsOfAcceptedTokenAsync()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestTokens.WithScope("jobs.read jobs.write"));

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        return fixture.Captured.Claims;
    }
}
