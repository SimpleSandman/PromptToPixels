using System.Net;
using System.Text.Json;

using PromptToPixels.Api.Jobs;
using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests the whole path a client sees: a job created with <c>POST /jobs</c> on the in-memory host, processed with a
/// scripted runner on the host's own repository, and read back with <c>GET /jobs/{id}</c>, for a clean run, a flag,
/// a skipped Refine, a failed Generate, a skipped Caption, and a read while Generate runs.
/// </summary>
/// <remarks>
/// Interview angle: acceptance tests that span the API and the Domain without any backend. The runner is a fake, so each
/// test names the exact outcome and duration of every stage, and the wire shows exactly the job's rules: the statuses,
/// the durations in whole milliseconds, and the fixed failure sentence. The scripted error text is shown not to reach
/// the body. Nothing hosts the processor, so each test calls it directly after the POST.
/// </remarks>
public class JobProcessingAcceptanceTests(FixedClockAndSeedApiFixture fixture)
    : IClassFixture<FixedClockAndSeedApiFixture>
{
    // The repository the Development host registers: the real JobRepository on the class's scratch database.
    private IJobRepository Store =>
        fixture.Host(Environments.Development).Services.GetRequiredService<IJobRepository>();

    // Proves a run in which all three stages succeed reads back as succeeded, with each stage succeeded and its exact
    // scripted durationMs, a completedAt, and no failure.
    [Fact]
    public async Task Get_AfterCleanRun_ShowsSucceededWithScriptedDurations()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep { Duration = TimeSpan.FromMilliseconds(1_500) });
        fake.Script(StageType.Generate, new FakeStep { Duration = TimeSpan.FromMilliseconds(16_857) });
        fake.Script(StageType.Caption, new FakeStep { Duration = TimeSpan.FromMilliseconds(4_250) });

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        (JsonElement job, _) = await GetAsync(client, id);
        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.Equal(["succeeded", "succeeded", "succeeded"], stages.Select(static stage => stage.GetProperty("status").GetString()));
        Assert.Equal([1500L, 16857L, 4250L], stages.Select(static stage => stage.GetProperty("durationMs").GetInt64()));
        Assert.Equal(JsonValueKind.String, job.GetProperty("completedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, job.GetProperty("failure").ValueKind);
    }

    // Proves a flag on Refine reads back as failed, with the failure of stage refine, kind out_of_scope, the reason on
    // the wire, and its fixed sentence, the stages failed, pending, pending, and no Generate call. One row for each
    // reason.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating, "content_rating", FailureMessages.ContentRating)]
    [InlineData(OutOfScopeReason.RealPerson, "real_person", FailureMessages.RealPerson)]
    public async Task Get_AfterRefineFlagged_ShowsOutOfScopeFailure(
        OutOfScopeReason reason,
        string wireReason,
        string sentence)
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, new FakeStep { Outcome = new StageFlagged(reason) });

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        (JsonElement job, _) = await GetAsync(client, id);
        JsonElement failure = job.GetProperty("failure");
        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];
        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal("refine", failure.GetProperty("stage").GetString());
        Assert.Equal("out_of_scope", failure.GetProperty("kind").GetString());
        Assert.Equal(wireReason, failure.GetProperty("reason").GetString());
        Assert.Equal(sentence, failure.GetProperty("message").GetString());
        Assert.Equal(["failed", "pending", "pending"], stages.Select(static stage => stage.GetProperty("status").GetString()));
        Assert.DoesNotContain(fake.Calls, static call => call.Stage == StageType.Generate);
    }

    // Proves a Refine that fails on both attempts reads back as skipped with attemptCount 2, and the job as succeeded.
    [Fact]
    public async Task Get_AfterRefineFailsTwice_ShowsRefineSkippedAndJobSucceeded()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Refine, Fails(), Fails());

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        (JsonElement job, _) = await GetAsync(client, id);
        JsonElement refine = job.GetProperty("stages")[0];
        Assert.Equal("skipped", refine.GetProperty("status").GetString());
        Assert.Equal(2, refine.GetProperty("attemptCount").GetInt32());
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
    }

    // Proves a Generate that fails on both attempts reads back as failed, with the failure of stage generate, kind error,
    // no reason, and the fixed sentence, and that the body does not hold the scripted error text.
    [Fact]
    public async Task Get_AfterGenerateFailsTwice_ShowsErrorFailureWithoutErrorText()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, Fails(), Fails());

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        (JsonElement job, string body) = await GetAsync(client, id);
        JsonElement failure = job.GetProperty("failure");
        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal("generate", failure.GetProperty("stage").GetString());
        Assert.Equal("error", failure.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, failure.GetProperty("reason").ValueKind);
        Assert.Equal(FailureMessages.Error, failure.GetProperty("message").GetString());
        Assert.DoesNotContain(JobTestData.Error, body, StringComparison.Ordinal);
    }

    // Proves a Caption that fails on both attempts reads back as skipped, with the job succeeded and no failure.
    [Fact]
    public async Task Get_AfterCaptionFailsTwice_ShowsCaptionSkippedAndNoFailure()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Caption, Fails(), Fails());

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        (JsonElement job, _) = await GetAsync(client, id);
        Assert.Equal("skipped", job.GetProperty("stages")[2].GetProperty("status").GetString());
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, job.GetProperty("failure").ValueKind);
    }

    // Proves a GET sent while Generate runs shows the job running, refine succeeded, generate running with a startedAt
    // and no completedAt, and caption pending. The callback only keeps the response, so nothing in it can throw into the
    // runner, and the test checks it after the processor returned.
    [Fact]
    public async Task Get_WhileGenerateRuns_ShowsRunningJob()
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        Guid id = await PostAsync(client);
        HttpStatusCode? statusDuringGenerate = null;
        string? bodyDuringGenerate = null;
        FakeStageRunner fake = new(fixture.Clock);
        fake.Script(StageType.Generate, new FakeStep
        {
            During = async _ =>
            {
                using HttpResponseMessage response =
                    await client.GetAsync("/jobs/" + id, TestContext.Current.CancellationToken);
                statusDuringGenerate = response.StatusCode;
                bodyDuringGenerate = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            },
        });

        await new JobProcessor(Store, fake, fixture.Clock).ProcessAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, statusDuringGenerate);
        Assert.NotNull(bodyDuringGenerate);
        using JsonDocument document = JsonDocument.Parse(bodyDuringGenerate);
        JsonElement job = document.RootElement;
        JsonElement[] stages = [.. job.GetProperty("stages").EnumerateArray()];
        Assert.Equal("running", job.GetProperty("status").GetString());
        Assert.Equal("succeeded", stages[0].GetProperty("status").GetString());
        Assert.Equal("running", stages[1].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, stages[1].GetProperty("startedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, stages[1].GetProperty("completedAt").ValueKind);
        Assert.Equal("pending", stages[2].GetProperty("status").GetString());
    }

    // A step that fails with the ordinary error text.
    private static FakeStep Fails()
    {
        return new FakeStep { Outcome = new StageFailed(JobTestData.Error) };
    }

    // Posts the ordinary prompt, asserts 202, and returns the new job's id.
    private static async Task<Guid> PostAsync(HttpClient client)
    {
        using ByteArrayContent content = RequestBody.Json(RequestBody.PromptOnly(JobTestData.Prompt));
        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("id").GetGuid();
    }

    // Reads the job with GET, asserts 200, and returns the parsed body and its text.
    private static async Task<(JsonElement Job, string Body)> GetAsync(HttpClient client, Guid id)
    {
        using HttpResponseMessage response = await client.GetAsync("/jobs/" + id, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        return (document.RootElement.Clone(), body);
    }
}
