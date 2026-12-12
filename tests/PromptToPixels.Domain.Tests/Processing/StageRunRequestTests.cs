using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Processing;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Processing;

/// <summary>
/// Tests StageRunRequest: two requests with the same six values are equal, and a change to any one value makes them
/// differ.
/// </summary>
/// <remarks>
/// Interview angle: a request of plain values instead of the job. Because the runner gets copies, it cannot change the
/// job, and because the request is a record, a test can compare a whole request with one expected value. Each member gets
/// its own row, so a member left out of the comparison would fail that row.
/// </remarks>
public class StageRunRequestTests
{
    // Proves two requests built from the same six values are equal and hash alike.
    [Fact]
    public void Equals_SameSixValues_AreEqual()
    {
        StageRunRequest first = Ordinary();
        StageRunRequest second = Ordinary();

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    // Proves a request that differs from the ordinary one in exactly one member is not equal to it, one row per member.
    [Theory]
    [InlineData("JobId")]
    [InlineData("Stage")]
    [InlineData("Attempt")]
    [InlineData("OriginalPrompt")]
    [InlineData("Seed")]
    [InlineData("WorkflowName")]
    public void Equals_OneValueDiffers_AreNotEqual(string member)
    {
        StageRunRequest ordinary = Ordinary();
        StageRunRequest changed = member switch
        {
            "JobId" => ordinary with { JobId = new Guid("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c") },
            "Stage" => ordinary with { Stage = StageType.Generate },
            "Attempt" => ordinary with { Attempt = 2 },
            "OriginalPrompt" => ordinary with { OriginalPrompt = JobTestData.Prompt + " " },
            "Seed" => ordinary with { Seed = JobTestData.Seed + 1 },
            "WorkflowName" => ordinary with { WorkflowName = "another-workflow" },
            _ => throw new ArgumentOutOfRangeException(nameof(member), member, "Unknown member."),
        };

        Assert.NotEqual(ordinary, changed);
    }

    // The request of a first Refine attempt of the ordinary job, every value written by name.
    private static StageRunRequest Ordinary()
    {
        return new StageRunRequest
        {
            JobId = JobTestData.RestoredId,
            Stage = StageType.Refine,
            Attempt = 1,
            OriginalPrompt = JobTestData.Prompt,
            Seed = JobTestData.Seed,
            WorkflowName = JobTestData.WorkflowName,
        };
    }
}
