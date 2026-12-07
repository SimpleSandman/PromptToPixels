using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using StoredJob = PromptToPixels.Data.Persistence.Job;
using StoredJobEvent = PromptToPixels.Data.Persistence.JobEvent;
using StoredJobStage = PromptToPixels.Data.Persistence.JobStage;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests JobMapping on plain objects, with no database and no context: new rows from a job, entry rows from entries,
/// a snapshot from rows, and the changes of a job copied onto loaded rows.
/// </summary>
/// <remarks>
/// Interview angle: the mapping is the seam between two models that share names. The Domain job and the generated
/// entities are both called Job, JobStage, and JobEvent, so the entities appear here only through aliases. Each test
/// builds its rows by hand and compares with literal values, so a column filled from the wrong value, a stage row left
/// out, or a fixed column overwritten shows up without a database. Times are compared by instant and, where a test says
/// so, by offset or kind as well.
/// </remarks>
public class JobMappingTests
{
    // Proves a new job becomes one job row with every value of the job, the given update time, Xmin at 0, and no entry
    // rows, and three stage rows with the job's id, the lower-case texts, sequences 1 to 3, no attempt, and the six
    // payload properties null.
    [Fact]
    public void ToNewRows_NewJob_GivesJobRowAndThreeStageRows()
    {
        Job job = JobTestData.NewJob();
        DateTime updatedAt = Utc(30);

        StoredJob row = JobMapping.ToNewRows(job, updatedAt);

        Assert.Equal(job.Id, row.Id);
        Assert.Equal("queued", row.Status);
        Assert.Equal("a lighthouse on a cliff at sunset", row.OriginalPrompt);
        Assert.Equal(1_234_567L, row.Seed);
        Assert.Equal("text-to-image", row.WorkflowName);
        Assert.Null(row.RequestedBy);
        Assert.Equal(Utc(0), row.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, row.CreatedAt.Kind);
        Assert.Null(row.CompletedAt);
        Assert.Equal(updatedAt, row.UpdatedAt);
        Assert.Equal(0u, row.Xmin);
        Assert.Empty(row.JobEvents);

        (string StageType, int Sequence, string Status)[] expected =
        [
            ("refine", 1, "pending"),
            ("generate", 2, "pending"),
            ("caption", 3, "pending"),
        ];
        Assert.Equal(expected, row.JobStages.Select(static stage => (stage.StageType, stage.Sequence, stage.Status)));
        Assert.All(row.JobStages, stage =>
        {
            Assert.Equal(job.Id, stage.JobId);
            Assert.Equal(0, stage.AttemptCount);
            Assert.Null(stage.LastError);
            Assert.Null(stage.OutOfScopeReason);
            Assert.Null(stage.StartedAt);
            Assert.Null(stage.CompletedAt);
            Assert.Null(stage.Engine);
            Assert.Null(stage.EngineVersion);
            Assert.Null(stage.ModelName);
            Assert.Null(stage.Input);
            Assert.Null(stage.Output);
            Assert.Null(stage.Metrics);
        });
    }

    // Proves an entry about the job becomes a row with the job id, no stage type, both statuses as job status texts,
    // the time as a Utc DateTime, the message, Id at 0, and neither navigation set.
    [Fact]
    public void ToEntryRows_JobEntry_GivesRowWithoutStageType()
    {
        Guid jobId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a61");
        JobStatusChanged entry = new(JobStatus.Queued, JobStatus.Running, JobTestData.At(1), "Work on the job began.");

        StoredJobEvent row = Assert.Single(JobMapping.ToEntryRows(jobId, [entry]));

        Assert.Equal(jobId, row.JobId);
        Assert.Null(row.StageType);
        Assert.Equal("queued", row.FromStatus);
        Assert.Equal("running", row.ToStatus);
        Assert.Equal(Utc(1), row.OccurredAt);
        Assert.Equal(DateTimeKind.Utc, row.OccurredAt.Kind);
        Assert.Equal("Work on the job began.", row.Message);
        Assert.Equal(0L, row.Id);
        Assert.Null(row.Job);
        Assert.Null(row.JobStage);
    }

    // Proves an entry about a stage becomes a row with the stage type text and both statuses as stage status texts,
    // with the key columns set as values and neither navigation set.
    [Fact]
    public void ToEntryRows_StageEntry_GivesRowWithStageTypeText()
    {
        Guid jobId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a62");
        StageStatusChanged entry = new(
            StageType.Generate,
            StageStatus.Pending,
            StageStatus.Running,
            JobTestData.At(3),
            "Attempt 1 of 2 started.");

        StoredJobEvent row = Assert.Single(JobMapping.ToEntryRows(jobId, [entry]));

        Assert.Equal(jobId, row.JobId);
        Assert.Equal("generate", row.StageType);
        Assert.Equal("pending", row.FromStatus);
        Assert.Equal("running", row.ToStatus);
        Assert.Equal(Utc(3), row.OccurredAt);
        Assert.Equal("Attempt 1 of 2 started.", row.Message);
        Assert.Equal(0L, row.Id);
        Assert.Null(row.Job);
        Assert.Null(row.JobStage);
    }

    // Proves the entries of a whole run come out in the same order and number: the job is built here through its own
    // methods, every stage succeeds, and the eight rows equal eight literal rows, position by position.
    [Fact]
    public void ToEntryRows_WholeRun_KeepsOrderAndCount()
    {
        Job job = JobTestData.Arrange(JobScenario.CaptionRunning);
        job.SucceedStage(StageType.Caption, JobTestData.At(6));

        IReadOnlyList<StoredJobEvent> rows = JobMapping.ToEntryRows(job.Id, job.PendingEvents);

        (string? StageType, string From, string To, DateTime OccurredAt, string Message)[] expected =
        [
            ("refine", "pending", "running", Utc(1), "Attempt 1 of 2 started."),
            (null, "queued", "running", Utc(1), "Work on the job began."),
            ("refine", "running", "succeeded", Utc(2), "The stage succeeded."),
            ("generate", "pending", "running", Utc(3), "Attempt 1 of 2 started."),
            ("generate", "running", "succeeded", Utc(4), "The stage succeeded."),
            ("caption", "pending", "running", Utc(5), "Attempt 1 of 2 started."),
            ("caption", "running", "succeeded", Utc(6), "The stage succeeded."),
            (null, "running", "succeeded", Utc(6), "Every stage succeeded or was skipped."),
        ];
        Assert.Equal(
            expected,
            rows.Select(static row => (row.StageType, row.FromStatus, row.ToStatus, row.OccurredAt, row.Message)));
        Assert.All(rows, row => Assert.Equal(job.Id, row.JobId));
    }

    // Proves an entry of a kind the mapping does not know is refused with InvalidOperationException, so a new kind of
    // entry cannot be stored without a stored form.
    [Fact]
    public void ToEntryRows_UnknownEntryKind_ThrowsInvalidOperation()
    {
        UnknownEntry entry = new(JobTestData.At(1), "An entry of no known kind.");

        Assert.Throws<InvalidOperationException>(() => JobMapping.ToEntryRows(Guid.NewGuid(), [entry]));
    }

    // Proves stored rows become a snapshot with every value of the job row and its stage rows, the token made from
    // Xmin, and the times at offset zero. The stage rows are given in reverse order, and the snapshot keeps that order,
    // because Restore sorts them.
    [Fact]
    public void ToSnapshot_StagesInReverseOrder_GivesEveryValue()
    {
        Guid jobId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a63");
        StoredJob row = new()
        {
            Id = jobId,
            Status = "failed",
            OriginalPrompt = "a lighthouse on a cliff at sunset",
            Seed = 42,
            WorkflowName = "text-to-image",
            RequestedBy = "test-requester",
            CreatedAt = Utc(0),
            CompletedAt = Utc(2),
            UpdatedAt = Utc(3),
            Xmin = 4242,
        };
        row.JobStages.Add(StageRow(jobId, "caption", 3));
        row.JobStages.Add(StageRow(jobId, "generate", 2));
        StoredJobStage refine = StageRow(jobId, "refine", 1);
        refine.Status = "failed";
        refine.AttemptCount = 1;
        refine.LastError = "simulated failure";
        refine.OutOfScopeReason = "real_person";
        refine.StartedAt = Utc(1);
        refine.CompletedAt = Utc(2);
        row.JobStages.Add(refine);

        JobSnapshot snapshot = JobMapping.ToSnapshot(row);

        StageSnapshot[] expectedStages =
        [
            JobTestData.PendingStage(StageType.Caption),
            JobTestData.PendingStage(StageType.Generate),
            JobTestData.StoredStage(
                StageType.Refine,
                StageStatus.Failed,
                attemptCount: 1,
                lastError: "simulated failure",
                reason: OutOfScopeReason.RealPerson,
                startedAt: JobTestData.At(1),
                completedAt: JobTestData.At(2)),
        ];
        JobSnapshot expected = new()
        {
            Id = jobId,
            Status = JobStatus.Failed,
            OriginalPrompt = "a lighthouse on a cliff at sunset",
            Seed = 42,
            WorkflowName = "text-to-image",
            RequestedBy = "test-requester",
            CreatedAt = JobTestData.At(0),
            CompletedAt = JobTestData.At(2),
            ConcurrencyToken = new ConcurrencyToken(4242),
            Stages = expectedStages,
        };
        Assert.Equal(expectedStages, snapshot.Stages);

        // The record compares its list by reference, so the list was compared above and is taken from expected here.
        Assert.Equal(expected, snapshot with { Stages = expected.Stages });
        Assert.Equal(TimeSpan.Zero, snapshot.CreatedAt.Offset);
        Assert.Equal(TimeSpan.Zero, snapshot.CompletedAt?.Offset);
        Assert.Equal(TimeSpan.Zero, snapshot.Stages[2].StartedAt?.Offset);
        Assert.Equal(TimeSpan.Zero, snapshot.Stages[2].CompletedAt?.Offset);
    }

    // Proves rows that cannot be read are refused with InvalidOperationException: an unknown job status text, an
    // unknown stage type text, an unknown reason text, and a time whose kind is not Utc. The same rows without the
    // defect are read first, so the defect alone causes the refusal.
    [Theory]
    [InlineData("UnknownJobStatus")]
    [InlineData("UnknownStageType")]
    [InlineData("UnknownReason")]
    [InlineData("TimeNotUtc")]
    public void ToSnapshot_UnreadableRow_ThrowsInvalidOperation(string defect)
    {
        _ = JobMapping.ToSnapshot(ReadableRow());
        StoredJob row = ReadableRow();
        switch (defect)
        {
            case "UnknownJobStatus":
                row.Status = "paused";
                break;
            case "UnknownStageType":
                row.JobStages.First().StageType = "upscale";
                break;
            case "UnknownReason":
                row.Status = "failed";
                row.JobStages.First().Status = "failed";
                row.JobStages.First().OutOfScopeReason = "unknown_reason";
                break;
            case "TimeNotUtc":
                row.CreatedAt = DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Unspecified);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect), defect, "Unknown defect.");
        }

        Assert.Throws<InvalidOperationException>(() => JobMapping.ToSnapshot(row));
    }

    // Proves Apply sets the values that can change and nothing else. The job ran Refine and failed Generate twice. The
    // rows hold an older state, fixed columns of their own (another id, prompt, seed, workflow name, requester, creation
    // time, and sequences), a reason on the caption row, and payload values of their own. After the call the changeable
    // values are the job's, and every fixed column and payload value is as it was.
    [Fact]
    public void Apply_ChangedJob_SetsChangeableValuesOnly()
    {
        Job job = JobTestData.Arrange(JobScenario.GenerateRunning);
        job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(4));
        job.StartStage(StageType.Generate, JobTestData.At(5));
        job.FailStage(StageType.Generate, JobTestData.Error, JobTestData.At(6));
        Guid storedId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a64");
        StoredJob row = new()
        {
            Id = storedId,
            Status = "running",
            OriginalPrompt = "a stored prompt",
            Seed = 7,
            WorkflowName = "stored-workflow",
            RequestedBy = "test-requester",
            CreatedAt = Utc(-60),
            CompletedAt = null,
            UpdatedAt = Utc(0),
        };
        row.JobStages.Add(StageRowWithPayload(storedId, "refine", 11));
        row.JobStages.Add(StageRowWithPayload(storedId, "generate", 12));
        StoredJobStage caption = StageRowWithPayload(storedId, "caption", 13);
        caption.OutOfScopeReason = "content_rating";
        row.JobStages.Add(caption);

        JobMapping.Apply(job, row, Utc(10));

        Assert.Equal("failed", row.Status);
        Assert.Equal(Utc(6), row.CompletedAt);
        Assert.Equal(Utc(10), row.UpdatedAt);
        Assert.Equal(storedId, row.Id);
        Assert.Equal("a stored prompt", row.OriginalPrompt);
        Assert.Equal(7L, row.Seed);
        Assert.Equal("stored-workflow", row.WorkflowName);
        Assert.Equal("test-requester", row.RequestedBy);
        Assert.Equal(Utc(-60), row.CreatedAt);

        (string StageType, int Sequence, string Status, int AttemptCount, string? LastError, string? Reason,
            DateTime? StartedAt, DateTime? CompletedAt)[] expectedStages =
        [
            ("refine", 11, "succeeded", 1, null, null, Utc(1), Utc(2)),
            ("generate", 12, "failed", 2, "simulated failure", null, Utc(5), Utc(6)),
            ("caption", 13, "pending", 0, null, null, null, null),
        ];
        Assert.Equal(
            expectedStages,
            row.JobStages.Select(static stage => (stage.StageType, stage.Sequence, stage.Status, stage.AttemptCount,
                stage.LastError, stage.OutOfScopeReason, stage.StartedAt, stage.CompletedAt)));
        Assert.All(row.JobStages, stage =>
        {
            Assert.Equal(storedId, stage.JobId);
            Assert.Equal("engine-" + stage.StageType, stage.Engine);
            Assert.Equal("1.0.0", stage.EngineVersion);
            Assert.Equal("model-" + stage.StageType, stage.ModelName);
            Assert.Equal("""{"steps":20}""", stage.Input);
            Assert.Equal("""{"count":1}""", stage.Output);
            Assert.Equal("""{"elapsed_ms":100}""", stage.Metrics);
        });
    }

    // Proves Apply refuses rows that lack one of the three stages with InvalidOperationException, and assigns nothing:
    // the job row and both stage rows keep their values.
    [Fact]
    public void Apply_RowsWithoutOneStage_ThrowsInvalidOperation()
    {
        Job job = JobTestData.Arrange(JobScenario.RefineRunning);
        Guid jobId = job.Id;
        StoredJob row = ReadableRow(jobId);
        StoredJobStage caption = row.JobStages.Single(static stage => stage.StageType == "caption");
        row.JobStages.Remove(caption);

        Assert.Throws<InvalidOperationException>(() => JobMapping.Apply(job, row, Utc(10)));

        Assert.Equal("queued", row.Status);
        Assert.Equal(Utc(0), row.UpdatedAt);
        Assert.All(row.JobStages, static stage => Assert.Equal("pending", stage.Status));
    }

    // A time the given number of seconds after 2026-11-26T12:00:00Z, the creation time of JobTestData, as a Utc DateTime.
    private static DateTime Utc(int seconds)
    {
        return new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);
    }

    // A readable queued job row with three pending stage rows, refine first, every time of kind Utc.
    private static StoredJob ReadableRow(Guid? jobId = null)
    {
        Guid id = jobId ?? new Guid("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a65");
        StoredJob row = new()
        {
            Id = id,
            Status = "queued",
            OriginalPrompt = "a lighthouse on a cliff at sunset",
            Seed = 42,
            WorkflowName = "text-to-image",
            RequestedBy = null,
            CreatedAt = Utc(0),
            CompletedAt = null,
            UpdatedAt = Utc(0),
            Xmin = 7,
        };
        row.JobStages.Add(StageRow(id, "refine", 1));
        row.JobStages.Add(StageRow(id, "generate", 2));
        row.JobStages.Add(StageRow(id, "caption", 3));
        return row;
    }

    // A pending stage row with no attempt and every optional value null.
    private static StoredJobStage StageRow(Guid jobId, string stageType, int sequence)
    {
        return new StoredJobStage
        {
            JobId = jobId,
            StageType = stageType,
            Sequence = sequence,
            Status = "pending",
            AttemptCount = 0,
        };
    }

    // A pending stage row whose six payload properties hold values of the test's own, named after the stage type.
    private static StoredJobStage StageRowWithPayload(Guid jobId, string stageType, int sequence)
    {
        StoredJobStage stage = StageRow(jobId, stageType, sequence);
        stage.Engine = "engine-" + stageType;
        stage.EngineVersion = "1.0.0";
        stage.ModelName = "model-" + stageType;
        stage.Input = """{"steps":20}""";
        stage.Output = """{"count":1}""";
        stage.Metrics = """{"elapsed_ms":100}""";
        return stage;
    }

    // An entry of a kind the mapping does not know.
    private sealed record UnknownEntry(DateTimeOffset OccurredAt, string Message) : JobEvent(OccurredAt, Message);
}
