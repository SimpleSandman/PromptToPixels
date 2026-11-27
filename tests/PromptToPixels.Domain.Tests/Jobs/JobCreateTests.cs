using System.Globalization;

using PromptToPixels.Domain.Jobs;

using Xunit;

using static PromptToPixels.Domain.Tests.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests Job.Create: the values of a new job, its three pending stages, its id, its creation time at offset zero, and
/// the few arguments it refuses.
/// </summary>
/// <remarks>
/// Interview angle: a factory that owns the invariants of a new aggregate. Create is the only way to make a new job, so
/// every job starts queued with the same three stages, and the id comes from the domain instead of from storage. The
/// tests pin each shape check on both sides of its boundary, and they show that request limits such as prompt length
/// are left to request validation on purpose.
/// </remarks>
public class JobCreateTests
{
    // Proves a new job holds the given values, is queued, has no requester, end time, or token, and has recorded
    // nothing: creating a job is not a status change.
    [Fact]
    public void Create_ReturnsQueuedJobWithGivenValues()
    {
        Job job = NewJob();

        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal("a lighthouse on a cliff at sunset", job.OriginalPrompt);
        Assert.Equal(1_234_567L, job.Seed);
        Assert.Equal("text-to-image", job.WorkflowName);
        Assert.Null(job.RequestedBy);
        Assert.Null(job.CompletedAt);
        Assert.Null(job.ConcurrencyToken);
        Assert.Empty(job.PendingEvents);
    }

    // Proves a creation time given at +02:00 is stored at offset zero with the same instant, so a stored time reads the
    // same whatever offset the caller used.
    [Fact]
    public void Create_TimeAtPlusTwo_StoresSameInstantAtOffsetZero()
    {
        DateTimeOffset plusTwo = new(2026, 11, 26, 14, 0, 0, TimeSpan.FromHours(2));

        Job job = Job.Create(Prompt, Seed, WorkflowName, plusTwo);

        Assert.Equal("2026-11-26T12:00:00.0000000+00:00", RoundTrip(job.CreatedAt));
    }

    // Proves the id is a version 7 Guid made from the creation time: its Version is 7, and the first 12 hex digits of its
    // "N" text, read as a number, equal the creation time in Unix milliseconds. The time has a millisecond part, so an id
    // made from whole seconds would fail.
    [Fact]
    public void Create_Id_IsVersion7WithCreationMilliseconds()
    {
        DateTimeOffset createdAt = new(2026, 11, 26, 12, 0, 0, 123, TimeSpan.Zero);

        Job job = Job.Create(Prompt, Seed, WorkflowName, createdAt);
        long millisecondsInId = long.Parse(
            job.Id.ToString("N")[..12],
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture);

        Assert.Equal(7, job.Id.Version);
        Assert.Equal(createdAt.ToUnixTimeMilliseconds(), millisecondsInId);
    }

    // Proves two jobs made from the same four values get different ids. Guid.CreateVersion7 fills the rest of the id with
    // random data, so jobs created in the same millisecond still differ.
    [Fact]
    public void Create_SameFourValues_GivesDifferentIds()
    {
        Job first = NewJob();
        Job second = NewJob();

        Assert.NotEqual(first.Id, second.Id);
    }

    // Proves each of the three stages sits at its place in the order with its sequence, is pending, has no attempt, and
    // has no error, reason, start time, or end time.
    [Theory]
    [InlineData(StageType.Refine, 1)]
    [InlineData(StageType.Generate, 2)]
    [InlineData(StageType.Caption, 3)]
    public void Create_EachStage_IsPendingWithNoAttempt(StageType type, int sequence)
    {
        Job job = NewJob();

        Assert.Equal(3, job.Stages.Count);
        JobStage stage = job.Stages[sequence - 1];
        Assert.Equal(type, stage.Type);
        Assert.Equal(sequence, stage.Sequence);
        Assert.Equal(StageStatus.Pending, stage.Status);
        Assert.Equal(0, stage.AttemptCount);
        Assert.Null(stage.LastError);
        Assert.Null(stage.OutOfScopeReason);
        Assert.Null(stage.StartedAt);
        Assert.Null(stage.CompletedAt);
    }

    // Proves a null original prompt and a null workflow name are each refused with ArgumentNullException naming that
    // parameter, so a caller learns which value was missing.
    [Theory]
    [InlineData("originalPrompt")]
    [InlineData("workflowName")]
    public void Create_NullText_ThrowsNamingTheParameter(string parameter)
    {
        Assert.Throws<ArgumentNullException>(parameter, () => CreateWithNull(parameter));
    }

    // Proves a negative seed is refused, naming seed, at -1 (the boundary) and at the far end of the range.
    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void Create_NegativeSeed_ThrowsNamingSeed(long seed)
    {
        Assert.Throws<ArgumentOutOfRangeException>("seed", () => Job.Create(Prompt, seed, WorkflowName, CreatedAt));
    }

    // Proves a seed of 0 (the boundary) and the largest seed are accepted and stored unchanged.
    [Theory]
    [InlineData(0L)]
    [InlineData(long.MaxValue)]
    public void Create_SeedAtEitherEnd_IsAccepted(long seed)
    {
        Job job = Job.Create(Prompt, seed, WorkflowName, CreatedAt);

        Assert.Equal(seed, job.Seed);
    }

    // Proves an empty original prompt, one of 5,000 characters, and a workflow name that names no workflow are all
    // accepted and stored unchanged. Such limits belong to request validation, not to the job.
    [Theory]
    [InlineData("EmptyPrompt")]
    [InlineData("LongPrompt")]
    [InlineData("UnknownWorkflow")]
    public void Create_ValuesLeftToRequestValidation_AreAccepted(string caseName)
    {
        (string originalPrompt, string workflowName) = caseName switch
        {
            "EmptyPrompt" => ("", WorkflowName),
            "LongPrompt" => (new string('a', 5_000), WorkflowName),
            "UnknownWorkflow" => (Prompt, "no-such-workflow"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Job job = Job.Create(originalPrompt, Seed, workflowName, CreatedAt);

        Assert.Equal(originalPrompt, job.OriginalPrompt);
        Assert.Equal(workflowName, job.WorkflowName);
    }

    // Proves a creation time one millisecond before the Unix epoch is refused with ArgumentOutOfRangeException naming
    // createdAt. Guid.CreateVersion7 throws for such a time, so Create checks first and names its own parameter.
    [Fact]
    public void Create_OneMillisecondBeforeUnixEpoch_ThrowsNamingCreatedAt()
    {
        DateTimeOffset beforeEpoch = DateTimeOffset.UnixEpoch.AddMilliseconds(-1);

        Assert.Throws<ArgumentOutOfRangeException>(
            "createdAt",
            () => Job.Create(Prompt, Seed, WorkflowName, beforeEpoch));
    }

    // Proves the Unix epoch itself is accepted (the other side of the boundary), stored at offset zero, and gives a
    // version 7 id.
    [Fact]
    public void Create_AtUnixEpoch_IsAccepted()
    {
        Job job = Job.Create(Prompt, Seed, WorkflowName, DateTimeOffset.UnixEpoch);

        Assert.Equal("1970-01-01T00:00:00.0000000+00:00", RoundTrip(job.CreatedAt));
        Assert.Equal(7, job.Id.Version);
    }

    // Calls Create with null for one text parameter. An unknown name throws, so a typo in a row can't pass without
    // testing anything.
    private static Job CreateWithNull(string parameter)
    {
        return parameter switch
        {
            "originalPrompt" => Job.Create(null!, Seed, WorkflowName, CreatedAt),
            "workflowName" => Job.Create(Prompt, Seed, null!, CreatedAt),
            _ => throw new ArgumentOutOfRangeException(nameof(parameter), parameter, "Unknown parameter."),
        };
    }
}
