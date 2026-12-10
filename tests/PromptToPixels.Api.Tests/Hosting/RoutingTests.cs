using System.Net;

using PromptToPixels.Api.Tests.Http;

using Xunit;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Tests what routing answers outside the three job routes, in memory: a path that does not exist, and a known path with
/// a method it does not take.
/// </summary>
/// <remarks>
/// <para>
/// Interview angle: the edges of a route table are part of the contract. An unknown path is a 404 with a problem details
/// body. A known path with the wrong method must say which methods it takes, in an <c>Allow</c> header.
/// </para>
/// <para>
/// The three method rows are observation rows: no page that was read gives routing's answer to a wrong method. Each
/// allows only 405 with an <c>Allow</c> header and pins the methods seen. Observed on 2026-12-10 with
/// Microsoft.AspNetCore.App 10.0.16, not documented.
/// </para>
/// </remarks>
public class RoutingTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // Proves a GET of a path that no route has answers 404 with a problem details body and the status member 404.
    [Fact]
    public async Task Get_UnknownPath_Answers404()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/no-such-route", TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    // Proves, as an observation, that GET /jobs, DELETE /jobs/{id}, and POST /jobs/{id} each answer 405 with an Allow
    // header that lists the methods the path takes. Observed on 2026-12-10 with Microsoft.AspNetCore.App 10.0.16, not
    // documented.
    [Theory]
    [InlineData("GET", "/jobs", "POST")]
    [InlineData("DELETE", "/jobs/{id}", "GET")]
    [InlineData("POST", "/jobs/{id}", "GET")]
    public async Task Request_WrongMethod_Answers405WithAllow(string method, string path, string allowed)
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        string url = path.Replace("{id}", Guid.NewGuid().ToString(), StringComparison.Ordinal);
        using HttpRequestMessage request = new(new HttpMethod(method), url);

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.NotEmpty(response.Content.Headers.Allow);
        Assert.Equal([allowed], response.Content.Headers.Allow);
    }
}
