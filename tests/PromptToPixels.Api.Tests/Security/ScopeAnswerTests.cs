using System.Net;
using System.Net.Http.Headers;
using System.Text;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests what a request with a valid token gets on each route, in memory, by the scopes its token holds: the route's own
/// answer with the right scope, and a 403 without it.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: 401 says "I do not know who you are", and 403 says "I know, and you may not". The 403 comes before the
/// handler runs, so it tells the caller nothing about the job: an id that exists, one that does not, and one that is no id
/// at all get the same answer.
/// </para>
/// <para>
/// Each refusal has a control beside it with the scope in place. The <c>WWW-Authenticate</c> header is looked for through
/// <c>response.Headers.NonValidated</c>, the view that neither parses nor validates a value when it is read.
/// </para>
/// <para>
/// The last test is an observation row: no page that was read says whether a request that routing itself refuses is asked
/// for the scope of the route. It pins what was seen. Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16, not
/// documented.
/// </para>
/// </remarks>
public class ScopeAnswerTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // The header that a 401 has and a 403 does not.
    private const string ChallengeHeader = "WWW-Authenticate";

    // Proves a token with the write scope alone creates a job.
    [Fact]
    public async Task Post_WriteScopeOnly_Answers202()
    {
        using HttpClient client = Client(Environments.Development, TestTokens.WithScope("jobs.write"));
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // Proves a valid body with a token that holds only the read scope, or no scope claim at all, answers 403 with a problem
    // details body and no challenge, and stores nothing.
    [Theory]
    [InlineData("Development", "jobs.read")]
    [InlineData("Production", "jobs.read")]
    [InlineData("Development", null)]
    [InlineData("Production", null)]
    public async Task Post_WithoutWriteScope_Answers403AndStoresNothing(string environmentName, string? scope)
    {
        using HttpClient client = Client(environmentName, TestTokens.WithScope(scope));
        int before = await fixture.CountJobsAsync(environmentName);
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        await AssertForbiddenAsync(response);
        Assert.Equal(before, await fixture.CountJobsAsync(environmentName));
    }

    // Proves a token with the read scope alone reads a job and its artifacts.
    [Theory]
    [InlineData("")]
    [InlineData("/artifacts")]
    public async Task Get_ReadScopeOnly_Answers200(string suffix)
    {
        Uri job = await CreateJobAsync(Environments.Development);
        using HttpClient client = Client(Environments.Development, TestTokens.WithScope("jobs.read"));

        using HttpResponseMessage response = await client.GetAsync(job + suffix, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Proves a token with only the write scope gets the same 403, with a problem details body and no challenge, for a job
    // that exists, for an id that no job has, and for a segment that is not a GUID, on both GET routes. So the scope is
    // checked before the id is looked at.
    [Theory]
    [InlineData("Development", "ExistingJob", "")]
    [InlineData("Production", "ExistingJob", "")]
    [InlineData("Development", "NewId", "")]
    [InlineData("Production", "NewId", "")]
    [InlineData("Development", "NotAGuid", "")]
    [InlineData("Production", "NotAGuid", "")]
    [InlineData("Development", "ExistingJob", "/artifacts")]
    [InlineData("Production", "ExistingJob", "/artifacts")]
    [InlineData("Development", "NewId", "/artifacts")]
    [InlineData("Production", "NewId", "/artifacts")]
    [InlineData("Development", "NotAGuid", "/artifacts")]
    [InlineData("Production", "NotAGuid", "/artifacts")]
    public async Task Get_WithoutReadScope_Answers403(string environmentName, string idCase, string suffix)
    {
        string path = idCase switch
        {
            "ExistingJob" => (await CreateJobAsync(environmentName)).ToString(),
            "NewId" => "/jobs/" + Guid.NewGuid(),
            "NotAGuid" => "/jobs/not-a-guid",
            _ => throw new ArgumentOutOfRangeException(nameof(idCase), idCase, "Unknown case."),
        };
        using HttpClient client = Client(environmentName, TestTokens.WithScope("jobs.write"));

        using HttpResponseMessage response = await client.GetAsync(path + suffix, TestContext.Current.CancellationToken);

        await AssertForbiddenAsync(response);
    }

    // Proves a token gets 403 for a job that exists when the read scope is there only in another form: an empty scope claim,
    // the scope in upper case, a longer text that starts with it, the scope in a claim named scp, and the scope in a claim
    // named SCOPE. The last two tokens have no claim named scope.
    [Theory]
    [InlineData("scope", "")]
    [InlineData("scope", "JOBS.READ")]
    [InlineData("scope", "jobs.readx")]
    [InlineData("scp", "jobs.read")]
    [InlineData("SCOPE", "jobs.read")]
    public async Task Get_ScopeInOtherForms_Answers403(string claimName, string value)
    {
        Uri job = await CreateJobAsync(Environments.Development);
        using HttpClient client = Client(Environments.Development, TestTokens.WithOneClaim(claimName, value));

        using HttpResponseMessage response = await client.GetAsync(job, TestContext.Current.CancellationToken);

        await AssertForbiddenAsync(response);
    }

    // Proves the read scope counts when it stands between two scopes that this API does not know.
    [Fact]
    public async Task Get_ScopeAmongSeveral_Answers200()
    {
        Uri job = await CreateJobAsync(Environments.Development);
        using HttpClient client = Client(Environments.Development, TestTokens.WithScope("openid jobs.read profile"));

        using HttpResponseMessage response = await client.GetAsync(job, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Proves, as an observation, what a valid token without the scope of the route gets for a request that routing refuses:
    // a POST whose content type the route does not take answered 415, and a path with a method it does not take answered
    // 405, each in place of a 403. Nothing was stored. Observed on 2027-01-01 with Microsoft.AspNetCore.App 10.0.16, not
    // documented.
    [Theory]
    [InlineData("PostTextPlain", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("GetJobs", HttpStatusCode.MethodNotAllowed)]
    public async Task Request_RoutingRefusalWithoutScope_AnswersAsObserved(string requestCase, HttpStatusCode observed)
    {
        bool isPost = string.Equals(requestCase, "PostTextPlain", StringComparison.Ordinal);
        using HttpClient client = Client(Environments.Development, TestTokens.WithScope(isPost ? "jobs.read" : null));
        int before = await fixture.CountJobsAsync(Environments.Development);
        using HttpRequestMessage request = new(isPost ? HttpMethod.Post : HttpMethod.Get, "/jobs");
        if (isPost)
        {
            byte[] body = Encoding.UTF8.GetBytes(RequestBody.PromptOnly(JobTestData.Prompt));
            request.Content = RequestBody.Bytes(body, "text/plain");
        }

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(before, await fixture.CountJobsAsync(Environments.Development));
        Assert.Equal(observed, response.StatusCode);
    }

    // A client of the environment's host with the given token in place of the default one.
    private HttpClient Client(string environmentName, string token)
    {
        HttpClient client = fixture.Host(environmentName).CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // Creates a job with the default token, which holds both scopes, and returns its address.
    private async Task<Uri> CreateJobAsync(string environmentName)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));

        using HttpResponseMessage created = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        return created.Headers.Location;
    }

    // Asserts a 403 with a problem details body and no challenge header.
    private static async Task AssertForbiddenAsync(HttpResponseMessage response)
    {
        await ResponseAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.False(
            response.Headers.NonValidated.Contains(ChallengeHeader),
            "The 403 has a " + ChallengeHeader + " header.");
    }
}
