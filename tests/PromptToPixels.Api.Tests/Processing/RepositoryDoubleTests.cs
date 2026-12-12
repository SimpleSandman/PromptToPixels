using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests the two repository doubles of the processor tests: StubJobRepository hands out its job and counts adds and
/// saves, and LoadHookJobRepository passes calls on, counts loads, and runs its action once, after the first load. No
/// database and no host.
/// </summary>
/// <remarks>
/// Interview angle: doubles that the race and refusal tests stand on. A refusal test proves "no save" by the stub's
/// count, and a race test puts a second writer between a load and a save through the hook, so a stub that counted wrong
/// or a hook that ran before the load or ran twice would let those tests pass for the wrong reason.
/// </remarks>
public class RepositoryDoubleTests
{
    // Proves the stub's GetAsync returns the job given to it, the same object, for the job's own id and for any other.
    [Fact]
    public async Task Stub_GetAsync_ReturnsGivenJobForAnyId()
    {
        Job job = JobTestData.NewJob();
        StubJobRepository stub = new(job);

        Job? own = await stub.GetAsync(job.Id, TestContext.Current.CancellationToken);
        Job? other = await stub.GetAsync(Guid.Empty, TestContext.Current.CancellationToken);

        Assert.Same(job, own);
        Assert.Same(job, other);
    }

    // Proves the stub counts two AddAsync calls, or two SaveAsync calls, keeps the job object of the latest call, and
    // leaves the other count and the other job untouched.
    [Theory]
    [InlineData("Add")]
    [InlineData("Save")]
    public async Task Stub_AddOrSave_CountsCalls(string caseName)
    {
        Job first = JobTestData.NewJob();
        Job second = JobTestData.NewJob();
        StubJobRepository stub = new(first);

        switch (caseName)
        {
            case "Add":
                await stub.AddAsync(first, TestContext.Current.CancellationToken);
                await stub.AddAsync(second, TestContext.Current.CancellationToken);
                Assert.Equal(2, stub.AddCalls);
                Assert.Same(second, stub.LastAdded);
                Assert.Equal(0, stub.SaveCalls);
                Assert.Null(stub.LastSaved);
                break;
            case "Save":
                await stub.SaveAsync(first, TestContext.Current.CancellationToken);
                await stub.SaveAsync(second, TestContext.Current.CancellationToken);
                Assert.Equal(2, stub.SaveCalls);
                Assert.Same(second, stub.LastSaved);
                Assert.Equal(0, stub.AddCalls);
                Assert.Null(stub.LastAdded);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case.");
        }
    }

    // Proves the first GetAsync returns the inner repository's job and runs the action once with that job, after the
    // load: the load count the action sees is already 1.
    [Fact]
    public async Task LoadHook_FirstGet_ReturnsInnerJobAndRunsActionOnceAfterLoad()
    {
        Job job = JobTestData.NewJob();
        List<(Job? Job, int LoadCount)> runs = [];
        LoadHookJobRepository? hook = null;
        hook = new LoadHookJobRepository(new StubJobRepository(job), loaded =>
        {
            runs.Add((loaded, hook!.LoadCount));
            return Task.CompletedTask;
        });

        Job? returned = await hook.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Same(job, returned);
        (Job? seen, int loadCountDuringAction) = Assert.Single(runs);
        Assert.Same(job, seen);
        Assert.Equal(1, loadCountDuringAction);
    }

    // Proves a second GetAsync does not run the action again, and that the load count is 2.
    [Fact]
    public async Task LoadHook_SecondGet_DoesNotRunActionAgain()
    {
        Job job = JobTestData.NewJob();
        int actions = 0;
        LoadHookJobRepository hook = new(new StubJobRepository(job), _ =>
        {
            actions++;
            return Task.CompletedTask;
        });

        await hook.GetAsync(job.Id, TestContext.Current.CancellationToken);
        await hook.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.Equal(1, actions);
        Assert.Equal(2, hook.LoadCount);
    }

    // Proves AddAsync, or SaveAsync, passes the same job object on to the inner repository once, and does not load.
    [Theory]
    [InlineData("Add")]
    [InlineData("Save")]
    public async Task LoadHook_AddOrSave_PassesSameJobOn(string caseName)
    {
        Job passed = JobTestData.NewJob();
        StubJobRepository inner = new(JobTestData.NewJob());
        LoadHookJobRepository hook = new(inner, static _ => Task.CompletedTask);

        switch (caseName)
        {
            case "Add":
                await hook.AddAsync(passed, TestContext.Current.CancellationToken);
                Assert.Equal(1, inner.AddCalls);
                Assert.Same(passed, inner.LastAdded);
                Assert.Equal(0, inner.SaveCalls);
                break;
            case "Save":
                await hook.SaveAsync(passed, TestContext.Current.CancellationToken);
                Assert.Equal(1, inner.SaveCalls);
                Assert.Same(passed, inner.LastSaved);
                Assert.Equal(0, inner.AddCalls);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case.");
        }

        Assert.Equal(0, hook.LoadCount);
    }
}
