using System.Net;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>GET /jobs/{id}</c>, in memory: a job that a POST made, an id that no job has, and an id segment that is not
/// a GUID, in Development and in Production.
/// </summary>
/// <remarks>
/// Interview angle: a malformed id is a bad request, not a missing resource. The route has no constraint on the id, so a
/// segment that is not a GUID reaches the parameter's own parsing and gives 400, while a well-formed id that no job has
/// gives 404. Both answers are problem details bodies that the framework writes, and neither echoes the segment.
/// </remarks>
public class GetJobTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // A GUID text with its last digit missing.
    private const string ShortGuid = "0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5";

    // Proves a GET of a job that a POST made answers 200 with a JSON body.
    [Fact]
    public async Task Get_JobMadeByPost_Answers200WithJson()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));
        using HttpResponseMessage created = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.NotNull(created.Headers.Location);

        using HttpResponseMessage response = await client.GetAsync(created.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RequestBody.JsonMediaType, response.Content.Headers.ContentType?.MediaType);
    }

    // Proves a GET of an id that no job has answers 404 with a problem details body and the status member 404.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Get_UnknownId_Answers404(string environmentName)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + Guid.NewGuid(), TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    // Proves an id segment that is not a GUID, and a GUID text with its last digit missing, answer 400 with a problem
    // details body, the status member 400, and no segment text in the body.
    [Theory]
    [InlineData("Development", "not-a-guid")]
    [InlineData("Production", "not-a-guid")]
    [InlineData("Development", ShortGuid)]
    [InlineData("Production", ShortGuid)]
    public async Task Get_SegmentNotAGuid_Answers400(string environmentName, string segment)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/jobs/" + segment, TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, segment);
    }
}
