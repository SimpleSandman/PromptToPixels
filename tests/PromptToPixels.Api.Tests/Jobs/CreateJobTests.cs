using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.Domain.Requests;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>POST /jobs</c> for accepted requests, in memory on the class's scratch database: the 202 and its link, the
/// job body and its exact members, the seed and the workflow name with and without a value, the stored job, and the
/// forms of a valid body the API accepts.
/// </summary>
/// <remarks>
/// Interview angle: an HTTP contract checked by meaning, not by text. Every body is parsed, ids and times are compared
/// as parsed values, and each time is checked for offset zero, so the tests pin what a client can rely on and not how
/// the framework happens to format it. The job count is read through the host's own context factory, so a test shows
/// that a 202 stored exactly one job.
/// </remarks>
public class CreateJobTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // The members of a job body, sorted ordinally.
    private static readonly string[] JobMembers =
        ["completedAt", "createdAt", "failure", "id", "prompt", "seed", "stages", "status", "workflowName"];

    // The members of a stage in a job body, sorted ordinally.
    private static readonly string[] StageMembers =
        ["attemptCount", "completedAt", "durationMs", "startedAt", "status", "type"];

    // Proves a body with only a prompt is accepted with 202 and a JSON body.
    [Fact]
    public async Task Post_PromptOnly_Answers202WithJson()
    {
        using HttpClient client = Client();

        using HttpResponseMessage response = await PostAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(RequestBody.JsonMediaType, response.Content.Headers.ContentType?.MediaType);
    }

    // Proves the Location header of the 202 leads to the job: a GET of it answers 200.
    [Fact]
    public async Task Post_LocationFollowed_Answers200()
    {
        using HttpClient client = Client();
        using HttpResponseMessage created = await PostAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));
        Assert.NotNull(created.Headers.Location);

        using HttpResponseMessage loaded = await client.GetAsync(created.Headers.Location, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, loaded.StatusCode);
    }

    // Proves the 202 body of a new job: status queued, the prompt as sent, the default workflow name, no end time, and
    // no failure.
    [Fact]
    public async Task Post_NewJob_BodyIsQueued()
    {
        using HttpClient client = Client();

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal("queued", job.GetProperty("status").GetString());
        Assert.Equal(JobTestData.Prompt, job.GetProperty("prompt").GetString());
        Assert.Equal("text-to-image", job.GetProperty("workflowName").GetString());
        Assert.Equal(JsonValueKind.Null, job.GetProperty("completedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, job.GetProperty("failure").ValueKind);
    }

    // Proves the 202 body has exactly the nine job members, and each stage exactly the six stage members.
    [Fact]
    public async Task Post_NewJob_BodyHasExactlyTheListedMembers()
    {
        using HttpClient client = Client();

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(JobMembers, MemberNames(job));
        Assert.All(job.GetProperty("stages").EnumerateArray(), stage => Assert.Equal(StageMembers, MemberNames(stage)));
    }

    // Proves a new job has three stages, in the order refine, generate, caption, each pending with no attempt, no
    // times, and no duration.
    [Fact]
    public async Task Post_NewJob_StagesArePendingInOrder()
    {
        using HttpClient client = Client();

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];
        Assert.Equal(["refine", "generate", "caption"], stages.Select(static stage => stage.GetProperty("type").GetString()));
        Assert.All(stages, static stage =>
        {
            Assert.Equal("pending", stage.GetProperty("status").GetString());
            Assert.Equal(0, stage.GetProperty("attemptCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, stage.GetProperty("startedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, stage.GetProperty("completedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, stage.GetProperty("durationMs").ValueKind);
        });
    }

    // Proves a body with no seed member gets a seed that is a number from 0 to the largest long.
    [Fact]
    public async Task Post_NoSeed_PicksSeedInRange()
    {
        using HttpClient client = Client();

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(JsonValueKind.Number, job.GetProperty("seed").ValueKind);
        Assert.InRange(job.GetProperty("seed").GetInt64(), 0L, long.MaxValue);
    }

    // Proves a given seed is echoed exactly, read as a long: 0, 1234567, and the largest long.
    [Theory]
    [InlineData(0L)]
    [InlineData(1_234_567L)]
    [InlineData(long.MaxValue)]
    public async Task Post_Seed_EchoesIt(long seed)
    {
        using HttpClient client = Client();
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"seed\":"
            + seed.ToString(CultureInfo.InvariantCulture) + "}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.Equal(seed, job.GetProperty("seed").GetInt64());
    }

    // Proves a seed given as JSON null is accepted, and a seed is picked as for a body with no seed member.
    [Fact]
    public async Task Post_SeedNull_PicksSeedInRange()
    {
        using HttpClient client = Client();
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"seed\":null}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.InRange(job.GetProperty("seed").GetInt64(), 0L, long.MaxValue);
    }

    // Proves the workflow name text-to-image is echoed.
    [Fact]
    public async Task Post_WorkflowName_EchoesIt()
    {
        using HttpClient client = Client();
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"workflowName\":\"text-to-image\"}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.Equal("text-to-image", job.GetProperty("workflowName").GetString());
    }

    // Proves a workflow name given as JSON null is accepted with the default name.
    [Fact]
    public async Task Post_WorkflowNameNull_UsesDefault()
    {
        using HttpClient client = Client();
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"workflowName\":null}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.Equal(WorkflowNames.Default, job.GetProperty("workflowName").GetString());
    }

    // Proves the 202 body and the body of a GET of the new job are equal, member for member, with ids and times
    // compared as parsed values.
    [Fact]
    public async Task Post_ThenGet_BodiesAreEqual()
    {
        using HttpClient client = Client();
        JsonElement created = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));
        Guid id = created.GetProperty("id").GetGuid();

        using HttpResponseMessage response = await client.GetAsync("/jobs/" + id, TestContext.Current.CancellationToken);
        JsonElement loaded = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSameValue(created, loaded, "(root)");
    }

    // Proves the id parses as a GUID that is not empty, and createdAt parses as a time at offset zero.
    [Fact]
    public async Task Post_NewJob_IdIsGuidAndCreatedAtAtOffsetZero()
    {
        using HttpClient client = Client();

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.True(job.GetProperty("id").TryGetGuid(out Guid id));
        Assert.NotEqual(Guid.Empty, id);
        Assert.True(job.GetProperty("createdAt").TryGetDateTimeOffset(out DateTimeOffset createdAt));
        Assert.Equal(TimeSpan.Zero, createdAt.Offset);
    }

    // Proves two POSTs with the same body make two jobs with different ids, and the job count grows by two.
    [Fact]
    public async Task Post_SameBodyTwice_MakesTwoJobs()
    {
        using HttpClient client = Client();
        int before = await fixture.CountJobsAsync(Environments.Development);

        JsonElement first = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));
        JsonElement second = await AcceptedJobAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.NotEqual(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
        Assert.Equal(before + 2, await fixture.CountJobsAsync(Environments.Development));
    }

    // Proves a prompt of exactly 2,000 characters is accepted and echoed exactly.
    [Fact]
    public async Task Post_Prompt2000Characters_EchoesIt()
    {
        using HttpClient client = Client();
        string prompt = string.Concat(Enumerable.Repeat(JobTestData.Prompt + " ", 100))[..2000];

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(prompt));

        Assert.Equal(prompt, job.GetProperty("prompt").GetString());
    }

    // Proves a prompt with letters outside ASCII is accepted, and the parsed prompt equals the text sent.
    [Fact]
    public async Task Post_PromptOutsideAscii_EchoesIt()
    {
        using HttpClient client = Client();
        const string prompt = "a café by the fjord at dawn, åäö, 日の出";

        JsonElement job = await AcceptedJobAsync(client, RequestBody.PromptOnly(prompt));

        Assert.Equal(prompt, job.GetProperty("prompt").GetString());
    }

    // Proves the content type application/json with charset utf-8 is accepted.
    [Fact]
    public async Task Post_ContentTypeWithCharset_Answers202()
    {
        using HttpClient client = Client();
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json; charset=utf-8");

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // Proves a seed written as the string "42" is accepted, and the body holds 42 as a number.
    [Fact]
    public async Task Post_SeedAsString_ReadsNumber()
    {
        using HttpClient client = Client();
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"seed\":\"42\"}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.Equal(JsonValueKind.Number, job.GetProperty("seed").ValueKind);
        Assert.Equal(42L, job.GetProperty("seed").GetInt64());
    }

    // Proves member names in another case, such as PROMPT, are accepted.
    [Fact]
    public async Task Post_MemberNamesInOtherCase_Answers202()
    {
        using HttpClient client = Client();
        string json = "{\"PROMPT\":" + RequestBody.JsonString(JobTestData.Prompt) + "}";

        JsonElement job = await AcceptedJobAsync(client, json);

        Assert.Equal(JobTestData.Prompt, job.GetProperty("prompt").GetString());
    }

    // Proves a prompt that holds the safe tag, the one rating in scope, is accepted.
    [Fact]
    public async Task Post_PromptWithSafeTag_Answers202()
    {
        using HttpClient client = Client();

        using HttpResponseMessage response =
            await PostAsync(client, RequestBody.PromptOnly(JobTestData.Prompt + ", " + RatingTags.Safe));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    // Proves one 202 stores exactly one job: the count read through the host's context factory grows by one.
    [Fact]
    public async Task Post_OneJob_CountGrowsByOne()
    {
        using HttpClient client = Client();
        int before = await fixture.CountJobsAsync(Environments.Development);

        using HttpResponseMessage response = await PostAsync(client, RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(before + 1, await fixture.CountJobsAsync(Environments.Development));
    }

    // A client of the Development host.
    private HttpClient Client()
    {
        return fixture.Host(Environments.Development).CreateClient();
    }

    // Posts JSON text to /jobs as application/json.
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string json)
    {
        using ByteArrayContent content = RequestBody.Json(json);
        return await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
    }

    // Posts JSON text, asserts 202 with a JSON body, and returns the parsed body.
    private static async Task<JsonElement> AcceptedJobAsync(HttpClient client, string json)
    {
        using HttpResponseMessage response = await PostAsync(client, json);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(RequestBody.JsonMediaType, response.Content.Headers.ContentType?.MediaType);
        return await ReadJsonAsync(response);
    }

    // The parsed body of a response.
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using JsonDocument document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    // The member names of an object, sorted ordinally.
    private static string[] MemberNames(JsonElement element)
    {
        return [.. element.EnumerateObject().Select(static member => member.Name).Order(StringComparer.Ordinal)];
    }

    // Compares two JSON values member for member. An id is compared as a GUID and a member whose name ends in "At" as a
    // time, both parsed, so no text form of an id or a time is compared.
    private static void AssertSameValue(JsonElement expected, JsonElement actual, string memberName)
    {
        Assert.Equal(expected.ValueKind, actual.ValueKind);
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                Assert.Equal(MemberNames(expected), MemberNames(actual));
                foreach (JsonProperty member in expected.EnumerateObject())
                {
                    AssertSameValue(member.Value, actual.GetProperty(member.Name), member.Name);
                }

                break;
            case JsonValueKind.Array:
                JsonElement[] expectedItems = [.. expected.EnumerateArray()];
                JsonElement[] actualItems = [.. actual.EnumerateArray()];
                Assert.Equal(expectedItems.Length, actualItems.Length);
                for (int i = 0; i < expectedItems.Length; i++)
                {
                    AssertSameValue(expectedItems[i], actualItems[i], memberName);
                }

                break;
            case JsonValueKind.String when memberName == "id":
                Assert.Equal(expected.GetGuid(), actual.GetGuid());
                break;
            case JsonValueKind.String when memberName.EndsWith("At", StringComparison.Ordinal):
                Assert.Equal(expected.GetDateTimeOffset(), actual.GetDateTimeOffset());
                break;
            case JsonValueKind.String:
                Assert.Equal(expected.GetString(), actual.GetString());
                break;
            case JsonValueKind.Number:
                Assert.Equal(expected.GetInt64(), actual.GetInt64());
                break;
            default:
                // Null, true, and false are equal when their kinds are.
                break;
        }
    }
}
