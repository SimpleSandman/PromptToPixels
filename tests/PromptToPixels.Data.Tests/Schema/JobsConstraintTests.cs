using PromptToPixels.Data.Tests.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>
/// Tests every constraint of the table jobs by inserting rows: the status list, the seed, the required columns, the
/// key, and what the database leaves to the application.
/// </summary>
/// <remarks>
/// Interview angle: one rule per row. Each test inserts the valid job of the test data, with a new id, and changes one
/// column, so a refused row breaks exactly one constraint and the constraint the server names is never a matter of
/// order. A refusal is asserted by its error code and by the constraint or column the server names. Every refused row
/// leaves one error line in the log of the Postgres container, which is expected.
/// </remarks>
public class JobsConstraintTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves each of the five job statuses is accepted.
    [Theory]
    [InlineData("queued")]
    [InlineData("running")]
    [InlineData("succeeded")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public async Task Insert_EachJobStatus_IsAccepted(string status)
    {
        int inserted = await SchemaRow.Job(Guid.NewGuid()).With("status", status).InsertAsync(ConnectionString);

        Assert.Equal(1, inserted);
    }

    // Proves any other status is refused by ck_jobs_status: the C# member name, a stage status, and an empty text.
    [Theory]
    [InlineData("Queued")]
    [InlineData("pending")]
    [InlineData("")]
    public async Task Insert_OtherStatus_IsRefusedByStatusCheck(string status)
    {
        SchemaRow row = SchemaRow.Job(Guid.NewGuid()).With("status", status);

        await SchemaAssert.RefusedByConstraintAsync("23514", "ck_jobs_status", () => row.InsertAsync(ConnectionString));
    }

    // Proves a seed of zero and the largest bigint are accepted.
    [Theory]
    [InlineData(0L)]
    [InlineData(9223372036854775807L)]
    public async Task Insert_SeedZeroOrLargest_IsAccepted(long seed)
    {
        int inserted = await SchemaRow.Job(Guid.NewGuid()).With("seed", seed).InsertAsync(ConnectionString);

        Assert.Equal(1, inserted);
    }

    // Proves a negative seed is refused by ck_jobs_seed.
    [Fact]
    public async Task Insert_NegativeSeed_IsRefusedBySeedCheck()
    {
        SchemaRow row = SchemaRow.Job(Guid.NewGuid()).With("seed", -1L);

        await SchemaAssert.RefusedByConstraintAsync("23514", "ck_jobs_seed", () => row.InsertAsync(ConnectionString));
    }

    // Proves each of the seven required columns refuses NULL, with the server naming the column.
    [Theory]
    [InlineData("id")]
    [InlineData("status")]
    [InlineData("original_prompt")]
    [InlineData("seed")]
    [InlineData("workflow_name")]
    [InlineData("created_at")]
    [InlineData("updated_at")]
    public async Task Insert_RequiredColumnNull_IsRefusedNamingColumn(string column)
    {
        SchemaRow row = SchemaRow.Job(Guid.NewGuid()).With(column, null);

        await SchemaAssert.RefusedForColumnAsync(column, () => row.InsertAsync(ConnectionString));
    }

    // Proves the two optional columns accept a value. The valid row, used everywhere else, shows they accept NULL.
    [Fact]
    public async Task Insert_OptionalColumnsSet_IsAccepted()
    {
        SchemaRow row = SchemaRow.Job(Guid.NewGuid())
            .With("requested_by", "someone")
            .With("completed_at", FixedTime.Value);

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }

    // Proves a second job with the same id is refused by pk_jobs.
    [Fact]
    public async Task Insert_SameIdTwice_IsRefusedByPrimaryKey()
    {
        SchemaRow row = SchemaRow.Job(Guid.NewGuid());
        await row.InsertAsync(ConnectionString);

        await SchemaAssert.RefusedByConstraintAsync("23505", "pk_jobs", () => row.InsertAsync(ConnectionString));
    }

    // Proves the database leaves two rules to the application: a workflow name outside the application's list and a
    // prompt longer than the application allows are both accepted.
    [Theory]
    [InlineData("UnlistedWorkflowName")]
    [InlineData("LongPrompt")]
    public async Task Insert_ValueLeftToApplication_IsAccepted(string caseName)
    {
        SchemaRow row = caseName switch
        {
            "UnlistedWorkflowName" => SchemaRow.Job(Guid.NewGuid()).With("workflow_name", "not-a-workflow"),
            "LongPrompt" => SchemaRow.Job(Guid.NewGuid()).With("original_prompt", new string('a', 2001)),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Equal(1, await row.InsertAsync(ConnectionString));
    }
}
