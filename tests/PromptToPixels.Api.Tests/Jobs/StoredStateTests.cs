using System.Net;
using System.Text.Json;

using PromptToPixels.Api.Jobs;
using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>GET /jobs/{id}</c> on jobs stored in later states through the host's own repository, in memory: a running
/// job, a succeeded job, a job whose generate stage failed, and two jobs flagged as out of scope.
/// </summary>
/// <remarks>
/// Interview angle: the whole path from a stored row to the wire. No POST can reach these states yet, so each test
/// builds the job through the Domain's own methods and stores it with the host's registered repository, never with SQL,
/// and then reads it back over HTTP. Times are compared as parsed values at offset zero, and the failed job's stored
/// error text is shown not to reach the body.
/// </remarks>
public class StoredStateTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // Proves a stored GenerateRunning job reads back as running: refine succeeded with both times and 1000 ms, generate
    // running with a start time only, caption pending, and no end time or failure.
    [Fact]
    public async Task Get_GenerateRunning_ShowsRunningStages()
    {
        JsonElement job = await StoreAndGetAsync(JobScenario.GenerateRunning);
        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];

        Assert.Equal("running", job.GetProperty("status").GetString());
        Assert.Equal("succeeded", stages[0].GetProperty("status").GetString());
        Assert.Equal(JobTestData.At(1), Time(stages[0], "startedAt"));
        Assert.Equal(JobTestData.At(2), Time(stages[0], "completedAt"));
        Assert.Equal(1000L, stages[0].GetProperty("durationMs").GetInt64());
        Assert.Equal("running", stages[1].GetProperty("status").GetString());
        Assert.Equal(JobTestData.At(3), Time(stages[1], "startedAt"));
        Assert.Equal(JsonValueKind.Null, stages[1].GetProperty("completedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, stages[1].GetProperty("durationMs").ValueKind);
        Assert.Equal("pending", stages[2].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, job.GetProperty("completedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, job.GetProperty("failure").ValueKind);
    }

    // Proves a stored Succeeded job reads back as succeeded with an end time, every stage succeeded with a duration,
    // and no failure.
    [Fact]
    public async Task Get_Succeeded_ShowsEveryStageSucceeded()
    {
        JsonElement job = await StoreAndGetAsync(JobScenario.Succeeded);

        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.Equal(JobTestData.At(6), Time(job, "completedAt"));
        Assert.All(job.GetProperty("stages").EnumerateArray(), static stage =>
        {
            Assert.Equal("succeeded", stage.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Number, stage.GetProperty("durationMs").ValueKind);
        });
        Assert.Equal(JsonValueKind.Null, job.GetProperty("failure").ValueKind);
    }

    // Proves a stored GenerateFailed job reads back as failed, with the failure of stage generate, kind error, no
    // reason, and the fixed sentence, and that the body does not hold the stored error text.
    [Fact]
    public async Task Get_GenerateFailed_ShowsErrorFailureWithoutStoredText()
    {
        (JsonElement job, string body) = await StoreAndGetWithTextAsync(JobScenario.GenerateFailed);
        JsonElement failure = job.GetProperty("failure");

        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal("generate", failure.GetProperty("stage").GetString());
        Assert.Equal("error", failure.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, failure.GetProperty("reason").ValueKind);
        Assert.Equal(FailureMessages.Error, failure.GetProperty("message").GetString());
        Assert.DoesNotContain(JobTestData.Error, body, StringComparison.Ordinal);
    }

    // Proves a stored job flagged for the content rating, and one flagged as presenting a real person, read back as
    // failed with the failure of stage refine, kind out_of_scope, the reason, and its sentence, with refine failed and
    // the other stages pending.
    [Theory]
    [InlineData(JobScenario.RefineFlaggedContentRating, "content_rating", FailureMessages.ContentRating)]
    [InlineData(JobScenario.RefineFlaggedRealPerson, "real_person", FailureMessages.RealPerson)]
    public async Task Get_RefineFlagged_ShowsOutOfScopeFailure(JobScenario scenario, string reason, string message)
    {
        JsonElement job = await StoreAndGetAsync(scenario);
        JsonElement failure = job.GetProperty("failure");
        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];

        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal("refine", failure.GetProperty("stage").GetString());
        Assert.Equal("out_of_scope", failure.GetProperty("kind").GetString());
        Assert.Equal(reason, failure.GetProperty("reason").GetString());
        Assert.Equal(message, failure.GetProperty("message").GetString());
        Assert.Equal(["failed", "pending", "pending"], stages.Select(static stage => stage.GetProperty("status").GetString()));
    }

    // Stores the job of a scenario through the host's repository and returns the parsed body of its GET.
    private async Task<JsonElement> StoreAndGetAsync(JobScenario scenario)
    {
        (JsonElement job, _) = await StoreAndGetWithTextAsync(scenario);
        return job;
    }

    // Stores the job of a scenario through the host's repository, asserts the GET answers 200, and returns the parsed
    // body and its text.
    private async Task<(JsonElement Job, string Body)> StoreAndGetWithTextAsync(JobScenario scenario)
    {
        ApiTestFactory host = fixture.Host(Environments.Development);
        Job job = JobTestData.Arrange(scenario);
        await host.Services.GetRequiredService<IJobRepository>().AddAsync(job, TestContext.Current.CancellationToken);
        using HttpClient client = host.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/jobs/" + job.Id, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        return (document.RootElement.Clone(), body);
    }

    // A time member, parsed, after a check that it is at offset zero.
    private static DateTimeOffset Time(JsonElement element, string memberName)
    {
        DateTimeOffset time = element.GetProperty(memberName).GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, time.Offset);
        return time;
    }
}
