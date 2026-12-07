using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests the argument checks of JobRepository, with no database: null arguments, a job with a token given to AddAsync,
/// and a job without one given to SaveAsync, each refused before any context is asked for.
/// </summary>
/// <remarks>
/// Interview angle: fail before touching anything. A call that cannot be right is refused before the factory makes a
/// context, so it opens no connection and leaves the job as it was. The factory gets a connection string that is never
/// used, and its count shows that no context was made.
/// </remarks>
public class JobRepositoryGuardTests
{
    // A connection string that no test uses: every call here is refused before a context is made.
    private const string UnusedConnectionString = "Host=unused.invalid";

    // Proves the constructor refuses a null factory and a null clock with ArgumentNullException naming the parameter.
    [Theory]
    [InlineData("contextFactory")]
    [InlineData("timeProvider")]
    public void Constructor_NullArgument_ThrowsArgumentNull(string parameter)
    {
        TestContextFactory factory = new(UnusedConnectionString);
        FakeTimeProvider clock = new(FixedTime.Value);
        Func<object?> create = parameter switch
        {
            "contextFactory" => () => new JobRepository(null!, clock),
            "timeProvider" => () => new JobRepository(factory, null!),
            _ => throw new ArgumentOutOfRangeException(nameof(parameter), parameter, "Unknown parameter."),
        };

        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(create);

        Assert.Equal(parameter, exception.ParamName);
    }

    // Proves AddAsync and SaveAsync refuse a null job with ArgumentNullException naming the parameter job.
    [Theory]
    [InlineData(nameof(IJobRepository.AddAsync))]
    [InlineData(nameof(IJobRepository.SaveAsync))]
    public async Task AddOrSave_NullJob_ThrowsArgumentNull(string method)
    {
        IJobRepository repository = NewRepository(new TestContextFactory(UnusedConnectionString));
        Func<Task> call = method switch
        {
            nameof(IJobRepository.AddAsync) => () => repository.AddAsync(null!, TestContext.Current.CancellationToken),
            nameof(IJobRepository.SaveAsync) => () => repository.SaveAsync(null!, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown method."),
        };

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(call);

        Assert.Equal("job", exception.ParamName);
    }

    // Proves AddAsync refuses a job that has a token with InvalidOperationException, before the factory is asked for a
    // context, and leaves the job as it was.
    [Fact]
    public async Task AddAsync_JobWithToken_ThrowsBeforeAnyContext()
    {
        TestContextFactory factory = new(UnusedConnectionString);
        IJobRepository repository = NewRepository(factory);
        Job job = JobTestData.Arrange(JobScenario.RefineRunning);
        job.MarkSaved(new ConcurrencyToken(7));
        JobCapture before = JobCapture.Of(job);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.AddAsync(job, TestContext.Current.CancellationToken));

        Assert.Equal(0, factory.Created);
        Assert.Equal(before, JobCapture.Of(job));
    }

    // Proves SaveAsync refuses a job that has no token with InvalidOperationException, before the factory is asked for a
    // context, and leaves the job and its pending entries as they were.
    [Fact]
    public async Task SaveAsync_JobWithoutToken_ThrowsBeforeAnyContext()
    {
        TestContextFactory factory = new(UnusedConnectionString);
        IJobRepository repository = NewRepository(factory);
        Job job = JobTestData.Arrange(JobScenario.RefineRunning);
        JobCapture before = JobCapture.Of(job);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.SaveAsync(job, TestContext.Current.CancellationToken));

        Assert.Equal(0, factory.Created);
        Assert.Equal(before, JobCapture.Of(job));
    }

    // A repository on the given factory, with a clock at the fixed time.
    private static IJobRepository NewRepository(TestContextFactory factory)
    {
        return new JobRepository(factory, new FakeTimeProvider(FixedTime.Value));
    }
}
