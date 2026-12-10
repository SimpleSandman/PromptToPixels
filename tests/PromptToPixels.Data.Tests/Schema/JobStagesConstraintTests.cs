using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests every constraint of the table job_stages by inserting rows: the stage types and their sequences, the statuses,
/// the attempt count, the flag reason and its pairing with a failed stage, the required columns, the key, and the
/// foreign key to jobs.
/// </summary>
/// <remarks>
/// Interview angle: one rule per row, including rules that span two columns. Each test inserts its own job with a new
/// id and then the valid stage of the test data with one column changed, so a refused row breaks exactly one
/// constraint. The pairing check leaves a stage type outside the list to the type check, which is what keeps that true.
/// Every refused row leaves one error line in the log of the Postgres container, which is expected.
/// </remarks>
public class JobStagesConstraintTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves each stage type is accepted with its own sequence.
    [Theory]
    [InlineData("refine", 1)]
    [InlineData("generate", 2)]
    [InlineData("caption", 3)]
    public async Task Insert_StageTypeWithItsSequence_IsAccepted(string stageType, int sequence)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("stage_type", stageType).With("sequence", sequence);

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }

    // Proves a stage type with another type's sequence, or with sequence 0, is refused by ck_job_stages_sequence.
    [Theory]
    [InlineData("refine", 2)]
    [InlineData("generate", 3)]
    [InlineData("caption", 1)]
    [InlineData("refine", 0)]
    public async Task Insert_StageTypeWithOtherSequence_IsRefusedBySequenceCheck(string stageType, int sequence)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("stage_type", stageType).With("sequence", sequence);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_sequence",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves a stage type outside the list, the C# member name or an unknown type, is refused by
    // ck_job_stages_stage_type alone: the sequence check lets it through.
    [Theory]
    [InlineData("Refine")]
    [InlineData("upscale")]
    public async Task Insert_StageTypeOutsideList_IsRefusedByStageTypeCheck(string stageType)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("stage_type", stageType);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_stage_type",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the five stage statuses is accepted.
    [Theory]
    [InlineData("pending")]
    [InlineData("running")]
    [InlineData("succeeded")]
    [InlineData("failed")]
    [InlineData("skipped")]
    public async Task Insert_EachStageStatus_IsAccepted(string status)
    {
        Guid jobId = await InsertJobAsync();

        Assert.Equal(1, await SchemaRow.Stage(jobId).With("status", status).InsertAsync(ConnectionString));
    }

    // Proves any other status is refused by ck_job_stages_status: the C# member name and two job statuses.
    [Theory]
    [InlineData("Pending")]
    [InlineData("queued")]
    [InlineData("cancelled")]
    public async Task Insert_OtherStatus_IsRefusedByStatusCheck(string status)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("status", status);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_status",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves an attempt count of zero is accepted, and so is 3, above the limit that only the application knows.
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Insert_AttemptCountZeroOrAboveLimit_IsAccepted(int attemptCount)
    {
        Guid jobId = await InsertJobAsync();

        Assert.Equal(1, await SchemaRow.Stage(jobId).With("attempt_count", attemptCount).InsertAsync(ConnectionString));
    }

    // Proves a negative attempt count is refused by ck_job_stages_attempt_count.
    [Fact]
    public async Task Insert_NegativeAttemptCount_IsRefusedByAttemptCountCheck()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("attempt_count", -1);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_attempt_count",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the two flag reasons is accepted on a failed stage.
    [Theory]
    [InlineData("content_rating")]
    [InlineData("real_person")]
    public async Task Insert_ReasonOnFailedStage_IsAccepted(string reason)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("status", "failed").With("out_of_scope_reason", reason);

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }

    // Proves any other reason on a failed stage is refused by ck_job_stages_out_of_scope_reason: the C# member name and
    // an unknown reason.
    [Theory]
    [InlineData("ContentRating")]
    [InlineData("other")]
    public async Task Insert_OtherReason_IsRefusedByReasonCheck(string reason)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("status", "failed").With("out_of_scope_reason", reason);

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_out_of_scope_reason",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves a flag reason on a stage of any status other than failed is refused by ck_job_stages_reason_needs_failed.
    [Theory]
    [InlineData("pending")]
    [InlineData("running")]
    [InlineData("succeeded")]
    [InlineData("skipped")]
    public async Task Insert_ReasonOnStageNotFailed_IsRefusedByReasonNeedsFailed(string status)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With("status", status).With("out_of_scope_reason", "content_rating");

        await SchemaAssert.RefusedByConstraintAsync(
            "23514",
            "ck_job_stages_reason_needs_failed",
            () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the five required columns refuses NULL, with the server naming the column.
    [Theory]
    [InlineData("job_id")]
    [InlineData("stage_type")]
    [InlineData("sequence")]
    [InlineData("status")]
    [InlineData("attempt_count")]
    public async Task Insert_RequiredColumnNull_IsRefusedNamingColumn(string column)
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId).With(column, null);

        await SchemaAssert.RefusedForColumnAsync(column, () => row.InsertAsync(ConnectionString));
    }

    // Proves the ten optional columns accept values, the three jsonb columns included, on a failed stage flagged for
    // its content rating. The valid row, used everywhere else, shows they accept NULL.
    [Fact]
    public async Task Insert_OptionalColumnsSet_IsAccepted()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId)
            .With("status", "failed")
            .With("last_error", "simulated failure")
            .With("out_of_scope_reason", "content_rating")
            .With("started_at", FixedTime.Value)
            .With("completed_at", FixedTime.Value)
            .With("engine", "an engine")
            .With("engine_version", "1.0")
            .With("model_name", "a model")
            .With("input", """{"k": 1}""")
            .With("output", """{"k": 2}""")
            .With("metrics", """{"k": 3}""");

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }

    // Proves a second stage of the same type for the same job is refused by pk_job_stages.
    [Fact]
    public async Task Insert_SameStageTypeTwice_IsRefusedByPrimaryKey()
    {
        Guid jobId = await InsertJobAsync();
        SchemaRow row = SchemaRow.Stage(jobId);
        await row.InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync("23505", "pk_job_stages", () => row.InsertAsync(ConnectionString));
    }

    // Proves a stage for a job that does not exist is refused by fk_job_stages_jobs. No job is inserted.
    [Fact]
    public async Task Insert_JobMissing_IsRefusedByJobForeignKey()
    {
        SchemaRow row = SchemaRow.Stage(Guid.NewGuid());

        await SchemaAssert.RefusedByConstraintAsync(
            "23503",
            "fk_job_stages_jobs",
            () => row.InsertAsync(ConnectionString));
    }

    // Inserts the valid job of the test data with a new id, and returns the id.
    private async Task<Guid> InsertJobAsync()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        return jobId;
    }
}
