using System.Globalization;
using System.Net;
using System.Text.Json;

using PromptToPixels.Api.Tests.Hosting;
using PromptToPixels.Api.Tests.Http;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests <c>POST /jobs</c> with a fake clock and a fixed seed source swapped into the host: the creation time comes from
/// the clock, cut to whole microseconds, and the seed source is asked exactly when a request names no seed.
/// </summary>
/// <remarks>
/// Interview angle: swapping the two sources of change. The handler reads the clock once and asks for a seed only when
/// it needs one, so with both replaced by fakes, a test can name the exact time and seed a job gets and count the calls.
/// The swap goes through the host's own service collection, after the API's registrations.
/// </remarks>
public class FixedClockAndSeedTests(FixedClockAndSeedApiFixture fixture) : IClassFixture<FixedClockAndSeedApiFixture>
{
    // Proves createdAt is the fake clock's time cut to whole microseconds, at offset zero: the clock's seventh decimal
    // digit is dropped, not rounded.
    [Fact]
    public async Task Post_ClockWithSeventhDigit_CreatedAtIsCutToMicroseconds()
    {
        long ticks = FixedClockAndSeedApiFixture.ClockTime.UtcTicks;
        DateTimeOffset expected = new(ticks - (ticks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);

        JsonElement job = await PostAsync(RequestBody.PromptOnly(JobTestData.Prompt));

        DateTimeOffset createdAt = job.GetProperty("createdAt").GetDateTimeOffset();
        Assert.Equal(expected, createdAt);
        Assert.Equal(TimeSpan.Zero, createdAt.Offset);
    }

    // Proves a request with no seed member gets the fake source's value.
    [Fact]
    public async Task Post_NoSeed_GetsSourceValue()
    {
        JsonElement job = await PostAsync(RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(FixedClockAndSeedApiFixture.SeedValue, job.GetProperty("seed").GetInt64());
    }

    // Proves a request with no seed member asks the source exactly once.
    [Fact]
    public async Task Post_NoSeed_AsksSourceOnce()
    {
        int before = fixture.Seeds.Calls;

        await PostAsync(RequestBody.PromptOnly(JobTestData.Prompt));

        Assert.Equal(before + 1, fixture.Seeds.Calls);
    }

    // Proves a request with a seed member does not ask the source.
    [Fact]
    public async Task Post_Seed_DoesNotAskSource()
    {
        int before = fixture.Seeds.Calls;
        string json = "{\"prompt\":" + RequestBody.JsonString(JobTestData.Prompt) + ",\"seed\":"
            + 99.ToString(CultureInfo.InvariantCulture) + "}";

        await PostAsync(json);

        Assert.Equal(before, fixture.Seeds.Calls);
    }

    // Posts JSON text to the Development host, asserts 202, and returns the parsed body.
    private async Task<JsonElement> PostAsync(string json)
    {
        using HttpClient client = fixture.Host(Environments.Development).CreateClient();
        using ByteArrayContent content = RequestBody.Json(json);

        using HttpResponseMessage response = await client.PostAsync("/jobs", content, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}
