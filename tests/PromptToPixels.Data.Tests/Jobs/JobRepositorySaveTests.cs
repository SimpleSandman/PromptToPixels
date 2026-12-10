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
/// Tests JobRepository.SaveAsync against the local Postgres: the values and entries a save stores, a job row that is
/// updated on every save, saves in a row, the update time, earlier entries left alone, payload columns kept, a job
/// stored by SQL saved and loaded again, and one context for each call.
/// </summary>
/// <remarks>
/// Interview angle: write only what changed, but always touch the job row. A save loads the rows, so EF Core sends only
/// the values that differ, and a column the mapping does not know, such as a payload column written by other code,
/// keeps its value. The job row is updated on every save even when nothing in it changed, because that is what moves
/// its xmin and lets the token guard the stage rows too. Every stored value is checked by SQL on a connection of its
/// own.
/// </remarks>
public class JobRepositorySaveTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves a save after a stage start stores, by SQL, the job's new status, the refine stage's status, attempt count,
    // and start time, and the two new entries in the order the job recorded them, and that the job then holds the
    // row's new xmin as its token and no pending entries.
    [Fact]
    public async Task SaveAsync_StageStarted_StoresValuesEntriesAndNewToken()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        job.StartStage(StageType.Refine, JobTestData.At(1));
        JobEvent[] entries = [.. job.PendingEvents];

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        IReadOnlyList<string[]> rows = await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT j.status, s.status, s.attempt_count::text, (s.started_at = @started)::text FROM jobs j "
                + "JOIN job_stages s ON s.job_id = j.id WHERE j.id = @id AND s.stage_type = 'refine'",
            ("started", NpgsqlDbType.TimestampTz, JobTestData.At(1)),
            ("id", NpgsqlDbType.Uuid, job.Id));
        string[] expectedRow = ["running", "running", "1", "true"];
        Assert.Equal(expectedRow, Assert.Single(rows));
        string[] stored = EntryLines(await ReadEntryRowsAsync(job.Id));
        Assert.Equal(2, entries.Length);
        Assert.Equal(entries.Select(ExpectedLine), stored);
        uint xmin = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.Equal(new ConcurrencyToken(xmin), job.ConcurrencyToken);
        Assert.Empty(job.PendingEvents);
    }

    // Proves a save with nothing changed still updates the job row: the clock has not moved since the add, so the update
    // time is the same, yet xmin moves, the job gets the new value as its token, and no entry row is added.
    [Fact]
    public async Task SaveAsync_NothingChanged_StillMovesXmin()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        uint after = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.NotEqual(before, after);
        Assert.Equal(new ConcurrencyToken(after), job.ConcurrencyToken);
        Assert.Equal(0L, await CountEntryRowsAsync(job.Id));
    }

    // Proves two saves with the clock not advanced between them both update the job row: the second save, which
    // changes nothing, still moves xmin, and the job holds the new value.
    [Fact]
    public async Task SaveAsync_TwiceWithClockNotAdvanced_SecondStillMovesXmin()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        job.StartStage(StageType.Refine, JobTestData.At(1));
        await repository.SaveAsync(job, TestContext.Current.CancellationToken);
        uint afterFirst = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        uint afterSecond = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.NotEqual(afterFirst, afterSecond);
        Assert.Equal(new ConcurrencyToken(afterSecond), job.ConcurrencyToken);
    }

    // Proves a second save in a row succeeds with the token the first save stored on the job: the job starts and then
    // succeeds Refine, each followed by a save, and by SQL the refine stage is succeeded and the token equals xmin.
    [Fact]
    public async Task SaveAsync_SecondSaveInRow_SucceedsWithStoredToken()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        job.StartStage(StageType.Refine, JobTestData.At(1));
        await repository.SaveAsync(job, TestContext.Current.CancellationToken);
        uint afterFirst = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.Equal(new ConcurrencyToken(afterFirst), job.ConcurrencyToken);
        job.SucceedStage(StageType.Refine, JobTestData.At(2));

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        Assert.Equal("succeeded", await StageStatusAsync(job.Id, "refine"));
        uint afterSecond = await PersistenceRows.ReadXminAsync(ConnectionString, job.Id);
        Assert.Equal(new ConcurrencyToken(afterSecond), job.ConcurrencyToken);
    }

    // Proves updated_at after a save is the clock's time cut to whole microseconds: the clock moves from FixedTime.Value
    // by 1,234,567 ticks after the add, and updated_at is FixedTime.Value plus 1,234,560 ticks. The provider also cuts a
    // seventh digit of the seconds, so this test cannot tell the cut in StoredTime from the provider's own.
    // StoredTimeConversionTests shows the cut in StoredTime.
    [Fact]
    public async Task SaveAsync_ClockWithSeventhDigit_StoresCutUpdateTime()
    {
        FakeTimeProvider clock = new(FixedTime.Value);
        IJobRepository repository = NewRepository(clock);
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromTicks(1_234_567));

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        bool cut = await SchemaQuery.ScalarAsync<bool>(
            ConnectionString,
            "SELECT updated_at = @expected FROM jobs WHERE id = @id",
            ("expected", NpgsqlDbType.TimestampTz, FixedTime.Value.AddTicks(1_234_560)),
            ("id", NpgsqlDbType.Uuid, job.Id));
        Assert.True(cut);
    }

    // Proves a later save leaves earlier entry rows alone: the two rows stored by the add keep their ids and values, and
    // the one new row has a higher id than both.
    [Fact]
    public async Task SaveAsync_LaterSave_KeepsEarlierEntriesAndAddsHigherIds()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = RepositoryStates.Build(StoredJobState.RefineRunning);
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        IReadOnlyList<string[]> before = await ReadEntryRowsAsync(job.Id);
        job.SucceedStage(StageType.Refine, JobTestData.At(2));

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        IReadOnlyList<string[]> after = await ReadEntryRowsAsync(job.Id);
        Assert.Equal(2, before.Count);
        Assert.Equal(3, after.Count);
        Assert.Equal(before.Select(Joined), after.Take(2).Select(Joined));
        long newId = IdOf(after[2]);
        Assert.All(before, row => Assert.True(newId > IdOf(row)));
    }

    // Proves payload values written by SQL into the six columns of the refine stage row are kept by a save that changes
    // that row: the three texts are equal, and the three JSON documents hold the same value.
    [Fact]
    public async Task SaveAsync_PayloadWrittenBySql_KeepsSixValues()
    {
        const string engine = "test-engine";
        const string engineVersion = "1.0.0";
        const string modelName = "test-model";
        const string input = """{"steps":20,"width":512}""";
        const string output = """{"count":1}""";
        const string metrics = """{"elapsed_ms":1500}""";
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        await SchemaQuery.ExecuteAsync(
            ConnectionString,
            "UPDATE job_stages SET engine = @engine, engine_version = @version, model_name = @model, input = @input, "
                + "output = @output, metrics = @metrics WHERE job_id = @id AND stage_type = 'refine'",
            ("engine", NpgsqlDbType.Text, engine),
            ("version", NpgsqlDbType.Text, engineVersion),
            ("model", NpgsqlDbType.Text, modelName),
            ("input", NpgsqlDbType.Jsonb, input),
            ("output", NpgsqlDbType.Jsonb, output),
            ("metrics", NpgsqlDbType.Jsonb, metrics),
            ("id", NpgsqlDbType.Uuid, job.Id));
        job.StartStage(StageType.Refine, JobTestData.At(1));

        await repository.SaveAsync(job, TestContext.Current.CancellationToken);

        string[] row = Assert.Single(await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT engine, engine_version, model_name, input::text, output::text, metrics::text FROM job_stages "
                + "WHERE job_id = @id AND stage_type = 'refine'",
            ("id", NpgsqlDbType.Uuid, job.Id)));
        bool engineKept = string.Equals(engine, row[0], StringComparison.Ordinal);
        bool versionKept = string.Equals(engineVersion, row[1], StringComparison.Ordinal);
        bool modelKept = string.Equals(modelName, row[2], StringComparison.Ordinal);
        bool inputKept = JsonMeaning.AreEqual(input, row[3]);
        bool outputKept = JsonMeaning.AreEqual(output, row[4]);
        bool metricsKept = JsonMeaning.AreEqual(metrics, row[5]);
        Assert.True(engineKept);
        Assert.True(versionKept);
        Assert.True(modelKept);
        Assert.True(inputKept);
        Assert.True(outputKept);
        Assert.True(metricsKept);
        Assert.Equal("running", await StageStatusAsync(job.Id, "refine"));
    }

    // Proves a cancelled job with a requester, stored by SQL, survives a load, a save, and a second load: the second
    // load's capture equals the capture of the saved job, and by SQL the status is still cancelled and requested_by is
    // still stored.
    [Fact]
    public async Task GetSaveGet_CancelledJobStoredBySql_KeepsCaptureAndRequester()
    {
        IJobRepository repository = NewRepository(new FakeTimeProvider(FixedTime.Value));
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).With("status", "cancelled").With("requested_by", "test-requester")
            .InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).With("stage_type", "generate").With("sequence", 2).InsertAsync(ConnectionString);
        await SchemaRow.Stage(jobId).With("stage_type", "caption").With("sequence", 3).InsertAsync(ConnectionString);
        Job? first = await repository.GetAsync(jobId, TestContext.Current.CancellationToken);
        Assert.NotNull(first);

        await repository.SaveAsync(first, TestContext.Current.CancellationToken);
        JobCapture saved = JobCapture.Of(first);
        Job? second = await repository.GetAsync(jobId, TestContext.Current.CancellationToken);

        Assert.NotNull(second);
        Assert.Equal(saved, JobCapture.Of(second));
        string[] expectedRow = ["cancelled", "test-requester"];
        Assert.Equal(expectedRow, Assert.Single(await SchemaQuery.TextRowsAsync(
            ConnectionString,
            "SELECT status, requested_by FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId))));
    }

    // Proves each of AddAsync, GetAsync, and SaveAsync asks the factory for exactly one context: the count rises by one
    // across each call.
    [Fact]
    public async Task EveryCall_AsksFactoryForOneContext()
    {
        TestContextFactory factory = new(ConnectionString);
        IJobRepository repository = new JobRepository(factory, new FakeTimeProvider(FixedTime.Value));
        Job job = JobTestData.NewJob();

        int beforeAdd = factory.Created;
        await repository.AddAsync(job, TestContext.Current.CancellationToken);
        int afterAdd = factory.Created;
        Job? loaded = await repository.GetAsync(job.Id, TestContext.Current.CancellationToken);
        int afterGet = factory.Created;
        Assert.NotNull(loaded);
        loaded.StartStage(StageType.Refine, JobTestData.At(1));
        await repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        int afterSave = factory.Created;

        Assert.Equal(beforeAdd + 1, afterAdd);
        Assert.Equal(afterAdd + 1, afterGet);
        Assert.Equal(afterGet + 1, afterSave);
    }

    // A repository on a new counting factory for the fixture's database, with the given clock.
    private IJobRepository NewRepository(FakeTimeProvider clock)
    {
        return new JobRepository(new TestContextFactory(ConnectionString), clock);
    }

    // Reads the stored status of one stage of the job by SQL.
    private Task<string> StageStatusAsync(Guid jobId, string stageType)
    {
        return SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT status FROM job_stages WHERE job_id = @id AND stage_type = @stage",
            ("id", NpgsqlDbType.Uuid, jobId),
            ("stage", NpgsqlDbType.Text, stageType));
    }

    // Counts the job's entry rows by SQL.
    private Task<long> CountEntryRowsAsync(Guid jobId)
    {
        return SchemaQuery.ScalarAsync<long>(
            ConnectionString,
            "SELECT count(*) FROM job_events WHERE job_id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // Reads the job's entry rows by SQL, ordered by id: the id, the stage type or none, both statuses, the time in UTC
    // to the microsecond, and the message, each as text.
    private Task<IReadOnlyList<string[]>> ReadEntryRowsAsync(Guid jobId)
    {
        return SchemaQuery.TextRowsAsync(
            ConnectionString,
            """
            SELECT id::text, coalesce(stage_type, 'none'), from_status, to_status,
                to_char(occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US'), message
            FROM job_events WHERE job_id = @id ORDER BY id
            """,
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // The rows of ReadEntryRowsAsync as lines without the id, joined with a vertical bar.
    private static string[] EntryLines(IEnumerable<string[]> rows)
    {
        return [.. rows.Select(static row => string.Join("|", row.Skip(1)))];
    }

    // One row of ReadEntryRowsAsync as one line with every column, the id included, joined with a vertical bar.
    private static string Joined(string[] row)
    {
        return string.Join("|", row);
    }

    // The id of a row of ReadEntryRowsAsync, read with the invariant culture.
    private static long IdOf(string[] row)
    {
        return long.Parse(row[0], NumberStyles.None, CultureInfo.InvariantCulture);
    }

    // The line an entry should be stored as, in the form EntryLines gives. The texts come from the mapping classes, whose
    // texts StoredEnumTextTests pins as literals. An unknown kind of entry throws.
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
