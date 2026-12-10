using System.Globalization;

using Microsoft.Extensions.Time.Testing;

using NpgsqlTypes;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Data.Tests.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests JobRepository.AddAsync against the local Postgres: the job row and three stage rows it stores, the token it
/// gives the job, the update time from the clock, the order of the stored entries, the payload columns it leaves
/// empty, and a load that gives the same job back.
/// </summary>
/// <remarks>
/// Interview angle: one call for a whole aggregate. An add stores the job, its stages, and its entries in one
/// transaction, and every stored value is checked by SQL on a connection of its own, so nothing comes from a context's
/// memory. One test is a probe of the entry order: no documentation page that was read says in which order EF Core
/// inserts new rows of one table, and the entries must keep the order the job recorded them in. The repository saves
/// them one at a time for that reason, and the test reads them back by id and compares them position by position. Each
/// run of it is one sample, so the order counts as shown by a test, not as guaranteed.
/// </remarks>
public class JobRepositoryAddTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves an add of a new job stores, by SQL, one job row with the job's values and the status queued, three pending
    // stage rows with sequences 1 to 3 and no attempt, error, reason, or time, and no entry row.
    [Fact]
    public async Task AddAsync_NewJob_StoresJobRowAndThreePendingStages()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();

        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        IReadOnlyList<string[]> jobRows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT status, original_prompt, seed::text, workflow_name, (requested_by IS NULL)::text, "
                + "(created_at = @created)::text, (completed_at IS NULL)::text FROM jobs WHERE id = @id",
            ("created", NpgsqlDbType.TimestampTz, JobTestData.CreatedAt),
            ("id", NpgsqlDbType.Uuid, job.Id));
        string[] expectedJob = ["queued", "a lighthouse on a cliff at sunset", "1234567", "text-to-image", "true", "true", "true"];
        Assert.Equal(expectedJob, Assert.Single(jobRows));

        IReadOnlyList<string[]> stageRows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT stage_type, sequence::text, status, attempt_count::text, (last_error IS NULL AND "
                + "out_of_scope_reason IS NULL AND started_at IS NULL AND completed_at IS NULL)::text "
                + "FROM job_stages WHERE job_id = @id ORDER BY sequence",
            ("id", NpgsqlDbType.Uuid, job.Id));
        string[] expectedStages = ["refine|1|pending|0|true", "generate|2|pending|0|true", "caption|3|pending|0|true"];
        Assert.Equal(expectedStages, stageRows.Select(static row => string.Join("|", row)));

        Assert.Equal(0L, await CountEntryRowsAsync(job.Id));
    }

    // Proves that after an add the job's token equals the row's xmin read by SQL, and that the pending entries the job
    // held before the add are gone.
    [Fact]
    public async Task AddAsync_JobWithEntries_TakesRowXminAndEmptiesEntries()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = RepositoryStates.Build(StoredJobState.RefineRunning);
        Assert.NotEmpty(job.PendingEvents);

        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        uint xmin = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.Equal(new ConcurrencyToken(xmin), job.ConcurrencyToken);
        Assert.Empty(job.PendingEvents);
    }

    // Proves updated_at is the clock's time cut to whole microseconds: a clock at FixedTime.Value plus 1,234,567 ticks
    // gives FixedTime.Value plus 1,234,560 ticks. The provider also cuts a seventh digit of the seconds, so this test
    // cannot tell the cut in StoredTime from the provider's own. StoredTimeConversionTests shows the cut in StoredTime.
    [Fact]
    public async Task AddAsync_ClockWithSeventhDigit_StoresCutUpdateTime()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value.AddTicks(1_234_567)));
        Job job = JobTestData.NewJob();

        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        bool cut = await SchemaQuery.ScalarAsync<bool>(
            ConnectionString,
            "SELECT updated_at = @expected FROM jobs WHERE id = @id",
            ("expected", NpgsqlDbType.TimestampTz, FixedTime.Value.AddTicks(1_234_560)),
            ("id", NpgsqlDbType.Uuid, job.Id));
        Assert.True(cut);
    }

    // Proves the entries of a job that ran through all three stages before its first add are stored in the order the
    // job recorded them. The eight entries are copied before the add, because the add empties the list. The rows, read
    // by SQL ordered by id, are compared with them position by position: the count first, then the stage type text (or
    // none for an entry about the job), both status texts, the time in UTC to the microsecond, and the message. Each
    // stored row is first turned into the position of the entry it equals (-1 for none), and the positions are compared
    // as one short text, so a failure prints the whole order that was stored.
    [Fact]
    public async Task AddAsync_WholeRunBeforeFirstAdd_StoresEntriesInRecordedOrder()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = RepositoryStates.Build(StoredJobState.AllSucceeded);
        JobEvent[] entries = [.. job.PendingEvents];

        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        string[] expected = [.. entries.Select(ExpectedLine)];
        string[] stored = await ReadEntryLinesAsync(job.Id);
        string storedPositions = string.Join(",", stored.Select(line => Array.IndexOf(expected, line)));
        Assert.Equal(8, entries.Length);
        Assert.Equal(entries.Length, stored.Length);
        Assert.Equal("0,1,2,3,4,5,6,7", storedPositions);
        Assert.Equal(expected, stored);
    }

    // Proves an add leaves the six payload columns of all three stage rows NULL.
    [Fact]
    public async Task AddAsync_NewJob_LeavesSixPayloadColumnsNull()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();

        await repository.AddAsync(job, TestContext.Current.CancellationToken);

        long empty = await SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM job_stages WHERE job_id = @id AND engine IS NULL AND engine_version IS NULL "
                + "AND model_name IS NULL AND input IS NULL AND output IS NULL AND metrics IS NULL",
            ("id", NpgsqlDbType.Uuid, job.Id));
        Assert.Equal(3L, empty);
    }

    // Proves a job that was added and then loaded with a second call has the same capture as the job after its add:
    // every value, every stage value, the token, and no entries.
    [Fact]
    public async Task AddAsync_ThenGetAsync_GivesEqualCapture()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = RepositoryStates.Build(StoredJobState.GenerateRunning);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        JobCapture expected = JobCapture.Of(job);

        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(expected, JobCapture.Of(loaded));
    }

    // A repository on a new counting factory for the fixture's database, with the given clock.
    private IJobRepository NewRepository(FakeTimeProvider clock)
    {
        return new JobRepository(new TestContextFactory(ConnectionString), clock);
    }

    // Counts the job's entry rows by SQL.
    private Task<long> CountEntryRowsAsync(Guid jobId)
    {
        return SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM job_events WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // Reads the job's entry rows by SQL, ordered by id, each as one line: the stage type or none, both statuses, the
    // time in UTC to the microsecond, and the message, joined with a vertical bar.
    private async Task<string[]> ReadEntryLinesAsync(Guid jobId)
    {
        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            """
            SELECT coalesce(stage_type, 'none'), from_status, to_status,
                to_char(occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US'), message
            FROM job_events WHERE job_id = @id ORDER BY id
            """,
            ("id", NpgsqlDbType.Uuid, jobId));
        return [.. rows.Select(static row => string.Join("|", row))];
    }

    // The line an entry should be stored as, in the form ReadEntryLinesAsync reads. The texts come from the mapping
    // classes, whose texts StoredEnumTextTests pins as literals. An unknown kind of entry throws.
    private static string ExpectedLine(JobEvent entry)
    {
        return entry switch
        {
            StageStatusChanged change => Line(
                StageTypeText.ToStored(change.Stage),
                StageStatusText.ToStored(change.From),
                StageStatusText.ToStored(change.To),
                change.OccurredAt,
                change.Message),
            JobStatusChanged change => Line(
                "none",
                JobStatusText.ToStored(change.From),
                JobStatusText.ToStored(change.To),
                change.OccurredAt,
                change.Message),
            _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, "Unknown entry type."),
        };
    }

    // Joins the parts of one entry line, with the time in UTC to the microsecond, written with the invariant culture.
    private static string Line(string stageType, string from, string to, DateTimeOffset occurredAt, string message)
    {
        string time = occurredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff", CultureInfo.InvariantCulture);
        return string.Join("|", stageType, from, to, time, message);
    }
}
