using System.Net;
using System.Text.Json;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>GET /jobs/{id}/artifacts</c>, in memory: the empty list for a queued job and for a stored succeeded job, an
/// id that no job has, and an id segment that is not a GUID, in Development and in Production.
/// </summary>
/// <remarks>
/// Interview angle: a stub with a real contract. The route lists no artifacts yet, but it already checks that the job
/// exists and answers the same errors as the job route, so a client can code against it now. The body is checked as an
/// object with exactly one member, so a later artifact shape cannot slip in unnoticed.
/// </remarks>
public class GetJobArtifactsTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // A GUID text with its last digit missing.
    private const string ShortGuid = "0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5";

    // Proves the artifacts of a queued job, made by a POST, are an object whose one member, artifacts, is an empty array.
    [Fact]
    public async Task GetArtifacts_QueuedJob_AnswersEmptyList()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));
        using HttpResponseMessage created = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        string body = await created.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Guid id;
        using (JsonDocument document = JsonDocument.Parse(body))
        {
            id = document.RootElement.GetProperty("id").GetGuid();
        }

        await AssertEmptyArtifactsAsync(client, id);
    }

    // Proves the artifacts of a stored Succeeded job are the same empty list.
    [Fact]
    public async Task GetArtifacts_StoredSucceededJob_AnswersEmptyList()
    {
        ApiTestFactory host = fixture.Host(Environments.Development);
        Job job = JobTestData.Arrange(JobScenario.Succeeded);
        await host.Services.GetRequiredService<IJobRepository>().AddAsync(job, TestContext.Current.CancellationToken);
        using HttpClient client = host.CreateClient();

        await AssertEmptyArtifactsAsync(client, job.Id);
    }

    // Proves the artifacts of an id that no job has answer 404 with a problem details body and the status member 404.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task GetArtifacts_UnknownId_Answers404(string environmentName)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + Guid.NewGuid() + "/artifacts", TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.NotFound);
    }

    // Proves an id segment that is not a GUID, and a GUID text with its last digit missing, answer 400 with a problem
    // details body, the status member 400, and no segment text in the body.
    [Theory]
    [InlineData("Development", "not-a-guid")]
    [InlineData("Production", "not-a-guid")]
    [InlineData("Development", ShortGuid)]
    [InlineData("Production", ShortGuid)]
    public async Task GetArtifacts_SegmentNotAGuid_Answers400(string environmentName, string segment)
    {
        using HttpClient client = fixture.Host(environmentName).CreateClient();

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + segment + "/artifacts", TestContext.Current.CancellationToken);

        await ResponseAssert.ProblemAsync(response, HttpStatusCode.BadRequest, segment);
    }

    // Asserts 200 and a body that is an object whose one member, artifacts, is an empty array.
    private static async Task AssertEmptyArtifactsAsync(HttpClient client, Guid id)
    {
        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + id + "/artifacts", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using JsonDocument document = JsonDocument.Parse(body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonProperty member = Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal("artifacts", member.Name);
        Assert.Equal(JsonValueKind.Array, member.Value.ValueKind);
        Assert.Empty(member.Value.EnumerateArray());
    }
}
