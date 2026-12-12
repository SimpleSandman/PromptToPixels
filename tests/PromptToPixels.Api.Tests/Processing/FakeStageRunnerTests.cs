using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// Tests FakeStageRunner, the scripted runner of the processor tests: the default answer, scripted steps in order, one
/// queue per stage, the clock advance, the recorded calls, a thrown exception, the callback, a cancellation inside the
/// callback, a missing outcome, and a null clock. No database and no host.
/// </summary>
/// <remarks>
/// Interview angle: a test double is code too, so it gets tests of its own. Every processor test reads its expected
/// times and calls from this fake, so a fake that advanced the clock at the wrong moment, or mixed up two stages' queues,
/// would make those tests prove the wrong thing. Each step's duration is above zero where the clock matters, so an
/// advance can be told apart from none.
/// </remarks>
public class FakeStageRunnerTests
{
    // Proves a stage with no script answers StageSucceeded and leaves the clock where it was, for each stage.
    [Theory]
    [InlineData(StageType.Refine)]
    [InlineData(StageType.Generate)]
    [InlineData(StageType.Caption)]
    public async Task RunAsync_NoScript_SucceedsAndLeavesClock(StageType stage)
    {
        FakeTimeProvider clock = new(JobTestData.CreatedAt);
        FakeStageRunner fake = new(clock);

        StageOutcome outcome = await fake.RunAsync(Request(stage), TestContext.Current.CancellationToken);

        Assert.IsType<StageSucceeded>(outcome);
        Assert.Equal(JobTestData.CreatedAt, clock.GetUtcNow());
    }

    // Proves the scripted steps of one stage come back in the order they were added, the same outcome objects, and that
    // the default success follows once they are used up.
    [Fact]
    public async Task RunAsync_ScriptedSteps_ComeBackInOrderThenSuccess()
    {
        FakeStageRunner fake = new(new FakeTimeProvider(JobTestData.CreatedAt));
        StageFailed first = new(JobTestData.Error);
        StageFlagged second = new(OutOfScopeReason.ContentRating);
        fake.Script(StageType.Refine, new FakeStep { Outcome = first }, new FakeStep { Outcome = second });

        StageOutcome one = await fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken);
        StageOutcome two = await fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken);
        StageOutcome three = await fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken);

        Assert.Same(first, one);
        Assert.Same(second, two);
        Assert.IsType<StageSucceeded>(three);
    }

    // Proves a script for Refine leaves Generate and Caption at the default, and that their calls do not use up Refine's
    // step, which still comes back afterwards.
    [Fact]
    public async Task RunAsync_ScriptForOneStage_LeavesOtherStagesAtDefault()
    {
        FakeStageRunner fake = new(new FakeTimeProvider(JobTestData.CreatedAt));
        StageFailed scripted = new(JobTestData.Error);
        fake.Script(StageType.Refine, new FakeStep { Outcome = scripted });

        StageOutcome generate = await fake.RunAsync(Request(StageType.Generate), TestContext.Current.CancellationToken);
        StageOutcome caption = await fake.RunAsync(Request(StageType.Caption), TestContext.Current.CancellationToken);
        StageOutcome refine = await fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken);

        Assert.IsType<StageSucceeded>(generate);
        Assert.IsType<StageSucceeded>(caption);
        Assert.Same(scripted, refine);
    }

    // Proves a step's duration of 16,857 ms advances the clock by exactly that amount.
    [Fact]
    public async Task RunAsync_StepDuration_AdvancesClockByExactlyThat()
    {
        FakeTimeProvider clock = new(JobTestData.CreatedAt);
        FakeStageRunner fake = new(clock);
        fake.Script(StageType.Generate, new FakeStep { Duration = TimeSpan.FromMilliseconds(16_857) });

        await fake.RunAsync(Request(StageType.Generate), TestContext.Current.CancellationToken);

        Assert.Equal(JobTestData.CreatedAt.AddMilliseconds(16_857), clock.GetUtcNow());
    }

    // Proves Calls holds every request, the same objects, in call order across three stages, including the Generate call
    // whose step threw.
    [Fact]
    public async Task Calls_EveryRequest_KeptInCallOrderIncludingAThrow()
    {
        FakeStageRunner fake = new(new FakeTimeProvider(JobTestData.CreatedAt));
        fake.Script(StageType.Generate, new FakeStep { Exception = new InvalidOperationException(JobTestData.Error) });
        StageRunRequest refine = Request(StageType.Refine);
        StageRunRequest generate = Request(StageType.Generate);
        StageRunRequest caption = Request(StageType.Caption);

        await fake.RunAsync(refine, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fake.RunAsync(generate, TestContext.Current.CancellationToken));
        await fake.RunAsync(caption, TestContext.Current.CancellationToken);

        Assert.Collection(
            fake.Calls,
            call => Assert.Same(refine, call),
            call => Assert.Same(generate, call),
            call => Assert.Same(caption, call));
    }

    // Proves a step with an exception throws that same exception object, not a copy or a wrapper.
    [Fact]
    public async Task RunAsync_StepException_ThrowsThatSameObject()
    {
        FakeStageRunner fake = new(new FakeTimeProvider(JobTestData.CreatedAt));
        InvalidOperationException scripted = new(JobTestData.Error);
        fake.Script(StageType.Refine, new FakeStep { Exception = scripted });

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken));

        Assert.Same(scripted, thrown);
    }

    // Proves a step's callback runs once, with the request object of the call, while the clock still shows the time from
    // before the step's 1,500 ms, and that the clock advances after it.
    [Fact]
    public async Task RunAsync_StepCallback_RunsOnceWithRequestBeforeClockAdvances()
    {
        FakeTimeProvider clock = new(JobTestData.CreatedAt);
        FakeStageRunner fake = new(clock);
        List<(StageRunRequest Request, DateTimeOffset Time)> seen = [];
        fake.Script(StageType.Refine, new FakeStep
        {
            Duration = TimeSpan.FromMilliseconds(1_500),
            During = request =>
            {
                seen.Add((request, clock.GetUtcNow()));
                return Task.CompletedTask;
            },
        });
        StageRunRequest sent = Request(StageType.Refine);

        await fake.RunAsync(sent, TestContext.Current.CancellationToken);

        (StageRunRequest received, DateTimeOffset timeDuringCallback) = Assert.Single(seen);
        Assert.Same(sent, received);
        Assert.Equal(JobTestData.CreatedAt, timeDuringCallback);
        Assert.Equal(JobTestData.CreatedAt.AddMilliseconds(1_500), clock.GetUtcNow());
    }

    // Proves a token cancelled inside the callback makes the call throw exactly OperationCanceledException, and that the
    // step's 1,500 ms are not added to the clock.
    [Fact]
    public async Task RunAsync_TokenCancelledInCallback_ThrowsAndClockStays()
    {
        FakeTimeProvider clock = new(JobTestData.CreatedAt);
        FakeStageRunner fake = new(clock);
        using CancellationTokenSource cancellation =
            CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fake.Script(StageType.Refine, new FakeStep
        {
            Duration = TimeSpan.FromMilliseconds(1_500),
            During = _ =>
            {
                cancellation.Cancel();
                return Task.CompletedTask;
            },
        });

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => fake.RunAsync(Request(StageType.Refine), cancellation.Token));

        Assert.Equal(JobTestData.CreatedAt, clock.GetUtcNow());
    }

    // Proves a step whose outcome is set to null makes the call return null, which the processor tests need for a runner
    // that breaks its contract.
    [Fact]
    public async Task RunAsync_StepWithNoOutcome_ReturnsNull()
    {
        FakeStageRunner fake = new(new FakeTimeProvider(JobTestData.CreatedAt));
        fake.Script(StageType.Refine, new FakeStep { Outcome = null });

        StageOutcome outcome = await fake.RunAsync(Request(StageType.Refine), TestContext.Current.CancellationToken);

        Assert.Null(outcome);
    }

    // Proves a null clock throws ArgumentNullException naming clock.
    [Fact]
    public void Constructor_NullClock_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("clock", () => new FakeStageRunner(null!));
    }

    // A request of the ordinary job for the first attempt of a stage.
    private static StageRunRequest Request(StageType stage)
    {
        return new StageRunRequest
        {
            JobId = JobTestData.RestoredId,
            Stage = stage,
            Attempt = 1,
            OriginalPrompt = JobTestData.Prompt,
            Seed = JobTestData.Seed,
            WorkflowName = JobTestData.WorkflowName,
        };
    }
}
