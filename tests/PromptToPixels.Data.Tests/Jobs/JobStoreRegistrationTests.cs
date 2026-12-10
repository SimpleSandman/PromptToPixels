using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests DataServiceCollectionExtensions.AddJobStore: what a service provider built from its registrations hands out,
/// the clock it keeps or adds, the execution strategy of the contexts, its argument checks, and one add and load
/// through the registered repository on the class's scratch database.
/// </summary>
/// <remarks>
/// Interview angle: testing a composition root without a host. The registrations are checked through a real service
/// provider, the way a host would resolve them, instead of by reading the service collection's entries, so the tests
/// pin what an application gets and not how it is listed. The last test stores and loads a job through the resolved
/// repository, so the registrations are shown to work together against a real database. No assert receives the
/// connection string.
/// </remarks>
public class JobStoreRegistrationTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves the repository resolves to JobRepository, and that two requests give the same instance, so it is a
    // singleton.
    [Fact]
    public async Task AddJobStore_RepositoryResolvedTwice_IsSameJobRepository()
    {
        await using ServiceProvider provider = new ServiceCollection().AddJobStore(ConnectionString).BuildServiceProvider();

        IJobRepository first = provider.GetRequiredService<IJobRepository>();
        IJobRepository second = provider.GetRequiredService<IJobRepository>();

        Assert.IsType<JobRepository>(first);
        Assert.Same(first, second);
    }

    // Proves the provider hands out a context factory for the generated context.
    [Fact]
    public async Task AddJobStore_ContextFactoryResolved_IsContextFactory()
    {
        await using ServiceProvider provider = new ServiceCollection().AddJobStore(ConnectionString).BuildServiceProvider();

        object? factory = provider.GetService(typeof(IDbContextFactory<PromptToPixelsDbContext>));

        Assert.IsAssignableFrom<IDbContextFactory<PromptToPixelsDbContext>>(factory);
    }

    // Proves a context from the registered factory has an execution strategy that does not retry, because the
    // repository begins its transactions by hand.
    [Fact]
    public async Task AddJobStore_ContextExecutionStrategy_DoesNotRetry()
    {
        await using ServiceProvider provider = new ServiceCollection().AddJobStore(ConnectionString).BuildServiceProvider();
        IDbContextFactory<PromptToPixelsDbContext> factory =
            provider.GetRequiredService<IDbContextFactory<PromptToPixelsDbContext>>();

        await using PromptToPixelsDbContext context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);

        Assert.False(context.Database.CreateExecutionStrategy().RetriesOnFailure);
    }

    // Proves that with no clock registered before the call, the clock resolves to the system clock.
    [Fact]
    public async Task AddJobStore_NoClockRegistered_ResolvesSystemClock()
    {
        await using ServiceProvider provider = new ServiceCollection().AddJobStore(ConnectionString).BuildServiceProvider();

        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    // Proves that a clock registered before the call is kept, so a host or a test can supply its own.
    [Fact]
    public async Task AddJobStore_FakeClockRegisteredFirst_KeepsFakeClock()
    {
        FakeTimeProvider fakeClock = new(JobTestData.CreatedAt);
        ServiceCollection services = new();
        services.AddSingleton<TimeProvider>(fakeClock);

        await using ServiceProvider provider = services.AddJobStore(ConnectionString).BuildServiceProvider();

        Assert.Same(fakeClock, provider.GetRequiredService<TimeProvider>());
    }

    // Proves a null service collection is refused with ArgumentNullException naming services.
    [Fact]
    public void AddJobStore_NullServices_ThrowsArgumentNullException()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => DataServiceCollectionExtensions.AddJobStore(null!, "value-not-used"));

        Assert.Equal("services", exception.ParamName);
    }

    // Proves a null, empty, or blank connection string is refused with ArgumentException, or a type derived from it,
    // naming connectionString.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddJobStore_MissingConnectionString_ThrowsArgumentException(string? connectionString)
    {
        ServiceCollection services = new();

        ArgumentException exception = Assert.ThrowsAny<ArgumentException>(
            () => services.AddJobStore(connectionString!));

        Assert.Equal("connectionString", exception.ParamName);
    }

    // Proves a job added through the registered repository reads back equal, compared through JobCapture: the
    // registrations work together against the class's scratch database.
    [Fact]
    public async Task AddJobStore_JobAddedThenRead_ReadsEqualJob()
    {
        await using ServiceProvider provider = new ServiceCollection().AddJobStore(ConnectionString).BuildServiceProvider();
        IJobRepository repository = provider.GetRequiredService<IJobRepository>();
        Job job = JobTestData.Arrange(JobScenario.GenerateRunning);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        JobCapture expected = JobCapture.Of(job);

        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(expected, JobCapture.Of(loaded));
    }
}
