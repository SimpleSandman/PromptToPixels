using System.Net;
using System.Net.Http.Headers;

using PromptToPixels.Api.Tests.Http;
using PromptToPixels.Api.Tests.Jobs;
using PromptToPixels.Data.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Tests the 500 the API writes when the repository throws, in memory, in Development and in Production: for a POST,
/// for a GET of a job, and for a GET of its artifacts.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: an unhandled exception must not leak. The host's repository is <see cref="ThrowingJobRepository"/>,
/// whose exceptions carry a marker text, and each test shows that the 500 body holds neither the marker nor the
/// exception's type name, also in Development, where a developer exception page exists. The handlers catch nothing:
/// the exception handler that Program.cs adds writes the problem details 500.
/// </para>
/// <para>
/// The last test is an observation row: no page that was read gives the body of that 500 when the client's Accept
/// header excludes JSON. It allows only 500 and pins whether the body is empty. Observed on 2026-12-10 with
/// Microsoft.AspNetCore.App 10.0.16, not documented.
/// </para>
/// </remarks>
public class ErrorResponseTests(ThrowingRepositoryApiFixture fixture) : IClassFixture<ThrowingRepositoryApiFixture>
{
    // Proves a POST whose add throws, a GET of a job whose load throws, and a GET of its artifacts whose load throws
    // each answer 500 with a problem details body and the status member 500, holding neither the marker text nor the
    // type name of either exception.
    [Theory]
    [InlineData("Development", "PostJob")]
    [InlineData("Production", "PostJob")]
    [InlineData("Development", "GetJob")]
    [InlineData("Production", "GetJob")]
    [InlineData("Development", "GetArtifacts")]
    [InlineData("Production", "GetArtifacts")]
    public async Task Request_RepositoryThrows_Answers500WithoutExceptionText(string environmentName, string route)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();

        using HttpResponseMessage response = await SendAsync(client, route);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.InternalServerError, ThrowingJobRepository.Marker);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(StoredJobException), body, StringComparison.Ordinal);
    }

    // Proves, as an observation, that a GET whose load throws, with an Accept header that excludes JSON, answers 500,
    // the only outcome allowed, and pins whether the body is empty: it was. Observed on 2026-12-10 with
    // Microsoft.AspNetCore.App 10.0.16, not documented.
    [Fact]
    public async Task GetJob_RepositoryThrowsAcceptingTextOnly_Answers500()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/jobs/" + Guid.NewGuid());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(body);
    }

    // Sends the request of a route: a valid POST, or a GET of a job or of its artifacts.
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
