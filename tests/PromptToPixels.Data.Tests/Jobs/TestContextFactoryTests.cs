using Microsoft.EntityFrameworkCore;

using PromptToPixels.Data.Tests.Scratch;

using Xunit;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests TestContextFactory, the context factory of the repository tests: each call returns a new context and raises the
/// count by one, for the synchronous method and for the asynchronous one called through the interface.
/// </summary>
/// <remarks>
/// Interview angle: testing the instrument before trusting its reading. The repository tests read the factory's count to
/// show how many contexts a call asked for, so the count itself has to be right. The fixture's database gives a real
/// connection string, but no context opens a connection here. Contexts are compared in a local bool, so no context
/// reaches an assert.
/// </remarks>
public class TestContextFactoryTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves each of the two methods returns a new context on each call and raises the count by one per call: two
    // calls give two different contexts and the counts 1 and 2.
    [Theory]
    [InlineData(nameof(TestContextFactory.CreateDbContext))]
    [InlineData(nameof(TestContextFactory.CreateDbContextAsync))]
    public async Task CreateMethod_EachCall_ReturnsNewContextAndCountsIt(string method)
    {
        TestContextFactory factory = new(ConnectionString);

        await using PromptToPixelsDbContext first = await CreateAsync(factory, method);
        int afterFirst = factory.Created;
        await using PromptToPixelsDbContext second = await CreateAsync(factory, method);
        int afterSecond = factory.Created;

        bool different = !ReferenceEquals(first, second);
        Assert.True(different);
        Assert.Equal(1, afterFirst);
        Assert.Equal(2, afterSecond);
    }

    // Calls the named method. The asynchronous one is called through the interface, the way the repository calls it.
    // An unknown name throws.
    private static async Task<PromptToPixelsDbContext> CreateAsync(TestContextFactory factory, string method)
    {
        switch (method)
        {
            case nameof(TestContextFactory.CreateDbContext):
                return factory.CreateDbContext();
            case nameof(TestContextFactory.CreateDbContextAsync):
                IDbContextFactory<PromptToPixelsDbContext> asInterface = factory;
                return await asInterface.CreateDbContextAsync(TestContext.Current.CancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method.");
        }
    }
}
