using System.Net;

using PromptToPixels.Api.Seeds;
using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Tests that the API starts inside the test process on the class's scratch database, in Development and in
/// Production, and that it registers the services the job routes need. These are the probe of the hosting setup,
/// kept as tests.
/// </summary>
/// <remarks>
/// Interview angle: proving that a test host cannot reach the developer's database. In Development the API also reads
/// the user secret, which names the developer's own database, so these tests check that the test's connection string
/// wins: the host's own context factory reports the scratch database's name. Each test also checks the host's
/// environment name, so a win in "Development" really happened in Development. Database names are compared, never a
/// connection string.
/// </remarks>
public class HostStartTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // Proves a Development host starts with the scratch override and answers GET of an unknown job with 404, in the
    // environment that was asked for, with its content root in the Api project's folder.
    [Fact]
    public async Task Host_DevelopmentUnknownJob_Answers404()
    {
        ApiTestFactory host = fixture.Host(Environments.Development);
        using HttpClient client = host.CreateClient();

        using HttpResponseMessage response =
            await client.GetAsync("/jobs/" + Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        IHostEnvironment environment = host.Services.GetRequiredService<IHostEnvironment>();
        Assert.Equal(Environments.Development, environment.EnvironmentName);

        // Only the last folder name is compared, so a failure prints no local path.
        string contentRootFolder = Path.GetFileName(Path.TrimEndingDirectorySeparator(environment.ContentRootPath));
        Assert.Equal("PromptToPixels.Api", contentRootFolder);
    }

    // Proves the Development host's own context factory reports the scratch database's name, so the test's connection
    // string beat the user secret.
    [Fact]
    public void Host_Development_UsesScratchDatabase()
    {
        ApiTestFactory host = fixture.Host(Environments.Development);

        Assert.Equal(Environments.Development, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        Assert.Equal(fixture.DatabaseName, ApiFixture.HostDatabaseName(host));
    }

    // Proves a Production host starts with the scratch override, and its context factory reports the scratch database's
    // name.
    [Fact]
    public void Host_Production_UsesScratchDatabase()
    {
        ApiTestFactory host = fixture.Host(Environments.Production);

        Assert.Equal(Environments.Production, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        Assert.Equal(fixture.DatabaseName, ApiFixture.HostDatabaseName(host));
    }

    // Proves the host resolves IJobRepository to JobRepository, ISeedSource to RandomSeedSource, and TimeProvider to
    // TimeProvider.System.
    [Fact]
    public void Host_DevelopmentServices_ResolveToTheApiRegistrations()
    {
        IServiceProvider services = fixture.Host(Environments.Development).Services;

        Assert.IsType<JobRepository>(services.GetRequiredService<IJobRepository>());
        Assert.IsType<RandomSeedSource>(services.GetRequiredService<ISeedSource>());
        Assert.Same(TimeProvider.System, services.GetRequiredService<TimeProvider>());
    }
}
