using Microsoft.EntityFrameworkCore;

using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests what the timestamptz columns of the three tables accept and return through EF Core: a time of kind Utc comes
/// back with its kind and value, a time of another kind is refused, and a seventh decimal digit of the seconds is not
/// kept.
/// </summary>
/// <remarks>
/// Interview angle: a time round trip is only as exact as the column. timestamptz has a precision of one microsecond,
/// while a .NET DateTime counts in steps of 100 nanoseconds, so a value with a seventh decimal digit cannot come back
/// unchanged. Each test writes a time, reads it with a second context, and compares the kind and the ticks, never the
/// text of a time. Two tests record what Npgsql does where its documentation does not say: which exception refuses a
/// time that is not Utc, and whether the seventh digit is cut or rounded.
/// </remarks>
public class StoredTimeTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixed time of the tests as a DateTime of kind Utc: 2026-01-02 03:04:05.
    private static readonly DateTime FixedUtc = FixedTime.Value.UtcDateTime;

    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves the three time columns of jobs return a time of kind Utc with its kind and ticks: CreatedAt and UpdatedAt at
    // the fixed time, and CompletedAt one minute later, read by a second context.
    [Fact]
    public async Task JobTimes_Utc_ReadBackUtcWithSameTicks()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.CompletedAt = FixedUtc.AddMinutes(1);
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        Job read = await reader.Jobs.SingleAsync(entity => entity.Id == jobId, TestContext.Current.CancellationToken);

        Assert.Equal(DateTimeKind.Utc, read.CreatedAt.Kind);
        Assert.Equal(FixedUtc.Ticks, read.CreatedAt.Ticks);
        Assert.Equal(DateTimeKind.Utc, read.UpdatedAt.Kind);
        Assert.Equal(FixedUtc.Ticks, read.UpdatedAt.Ticks);
        Assert.Equal(DateTimeKind.Utc, read.CompletedAt?.Kind);
        Assert.Equal(FixedUtc.AddMinutes(1).Ticks, read.CompletedAt?.Ticks);
    }

    // Proves the two time columns of job_stages return a time of kind Utc with its kind and ticks: StartedAt at the fixed
    // time and CompletedAt one minute later on the refine stage, read by a second context.
    [Fact]
    public async Task StageTimes_Utc_ReadBackUtcWithSameTicks()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        JobStage refine = job.JobStages.Single(stage => string.Equals(stage.StageType, "refine", StringComparison.Ordinal));
        refine.StartedAt = FixedUtc;
        refine.CompletedAt = FixedUtc.AddMinutes(1);
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        JobStage read = await reader.JobStages.SingleAsync(
            stage => stage.JobId == jobId && stage.StageType == "refine",
            TestContext.Current.CancellationToken);

        Assert.Equal(DateTimeKind.Utc, read.StartedAt?.Kind);
        Assert.Equal(FixedUtc.Ticks, read.StartedAt?.Ticks);
        Assert.Equal(DateTimeKind.Utc, read.CompletedAt?.Kind);
        Assert.Equal(FixedUtc.AddMinutes(1).Ticks, read.CompletedAt?.Ticks);
    }

    // Proves the time column of job_events returns a time of kind Utc with its kind and ticks: an entry about the job,
    // from queued to running, saved with OccurredAt at the fixed time, gets an id above 0 from the database, and a second
    // context reads OccurredAt back.
    [Fact]
    public async Task EventTime_Utc_ReadsBackUtcWithSameTicks()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        JobEvent entry = new()
        {
            JobId = jobId,
            StageType = null,
            FromStatus = "queued",
            ToStatus = "running",
            OccurredAt = FixedUtc,
            Message = "Work on the job began.",
        };
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        writer.JobEvents.Add(entry);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(entry.Id > 0);
        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        JobEvent read = await reader.JobEvents.SingleAsync(
            candidate => candidate.Id == entry.Id,
            TestContext.Current.CancellationToken);

        Assert.Equal(DateTimeKind.Utc, read.OccurredAt.Kind);
        Assert.Equal(FixedUtc.Ticks, read.OccurredAt.Ticks);
    }

    // Proves a time of kind Local or Unspecified is refused: a new job whose CreatedAt is the fixed time with that kind
    // is added and saved, an exception is thrown, and no row with the job's id exists. Observed on 2026-12-05 with EF
    // Core 10.0.15, Npgsql 10.0.4, and PostgreSQL 18, and not documented: for both kinds the save threw
    // DbUpdateException with an ArgumentException as its inner exception. The other possible results, an
    // InvalidCastException inside, or either exception thrown directly, were not seen.
    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public async Task CreatedAt_NotUtc_IsRefused(DateTimeKind kind)
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.CreatedAt = DateTime.SpecifyKind(FixedUtc, kind);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        context.Jobs.Add(job);

        Exception? caught = await Record.ExceptionAsync(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        long stored = await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));

        // Only the types are compared, with GetType(), so a failure prints type names and never an exception message.
        Assert.NotNull(caught);
        Assert.Equal(0L, stored);
        Assert.Equal(typeof(DbUpdateException), caught.GetType());
        Assert.Equal(typeof(ArgumentException), caught.InnerException?.GetType());
    }

    // Proves what comes back for a seventh decimal digit of the seconds: a job saved with CreatedAt at the fixed time
    // plus 1,234,567 ticks is read by a second context. Observed on 2026-12-05 with EF Core 10.0.15, Npgsql 10.0.4, and
    // PostgreSQL 18, and not documented: the value came back as the fixed time plus 1,234,560 ticks, so the seventh
    // digit was cut. The other possible result, 1,234,570 ticks from rounding, was not seen.
    [Fact]
    public async Task CreatedAt_SeventhDigit_IsCut()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.CreatedAt = FixedUtc.AddTicks(1_234_567);
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        Job read = await reader.Jobs.SingleAsync(entity => entity.Id == jobId, TestContext.Current.CancellationToken);

        Assert.Equal(1_234_560L, read.CreatedAt.Ticks - FixedUtc.Ticks);
    }

    // Proves a value in whole microseconds comes back unchanged: a job saved with CreatedAt at the fixed time plus
    // 1,234,560 ticks is read back with exactly those ticks.
    [Fact]
    public async Task CreatedAt_WholeMicroseconds_ReadsBackUnchanged()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJobWithoutStages(jobId);
        job.CreatedAt = FixedUtc.AddTicks(1_234_560);
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        Job read = await reader.Jobs.SingleAsync(entity => entity.Id == jobId, TestContext.Current.CancellationToken);

        Assert.Equal(FixedUtc.AddTicks(1_234_560).Ticks, read.CreatedAt.Ticks);
    }
}
