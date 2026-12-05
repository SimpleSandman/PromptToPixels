using Microsoft.EntityFrameworkCore;

using Npgsql;

using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests what the three jsonb columns of a stage, written as text through EF Core, give back: the same value in other
/// text, the last of two duplicate keys, SQL NULL for a C# null, JSON null for the text null, and a refusal of text that
/// is not JSON.
/// </summary>
/// <remarks>
/// Interview angle: a jsonb column stores a value, not a text. The entity holds the JSON as a string, so it is tempting
/// to expect the same string back. The column keeps neither the white space nor the order of the keys, so every read
/// is compared by meaning with JsonMeaning, and one test shows that the text itself does change. A C# null and the
/// four characters null are stored differently, which the SQL checks show. The read-back texts are compared into a
/// local bool, so a failure never prints them.
/// </remarks>
public class StoredJsonTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // A JSON object written with extra white space and its keys out of order.
    private const string ObjectAsWritten = """{ "b" : 2,   "a":1, "list":[1, 2 ,3], "t":"x y" }""";

    // The same JSON value as ObjectAsWritten, written compactly with its keys in order.
    private const string SameObjectCompact = """{"a":1,"b":2,"list":[1,2,3],"t":"x y"}""";

    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves, for each of Input, Output, and Metrics on the refine stage, that an object written as text is read back by
    // a second context as a text with the same meaning as the compact form of that object.
    [Theory]
    [InlineData("Input")]
    [InlineData("Output")]
    [InlineData("Metrics")]
    public async Task JsonColumn_ObjectWritten_ReadsBackSameMeaning(string column)
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        SetJson(RefineOf(job), column, ObjectAsWritten);
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        string? readBack = GetJson(await LoadRefineAsync(reader, jobId), column);

        bool sameMeaning = readBack is not null && JsonMeaning.AreEqual(readBack, SameObjectCompact);
        Assert.True(sameMeaning);
    }

    // Proves the text read back from Input is not the text that was written, by an ordinal comparison.
    [Fact]
    public async Task Input_ObjectWritten_ReadsBackOtherText()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        RefineOf(job).Input = ObjectAsWritten;
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        string? readBack = (await LoadRefineAsync(reader, jobId)).Input;

        Assert.NotNull(readBack);
        bool sameText = string.Equals(readBack, ObjectAsWritten, StringComparison.Ordinal);
        Assert.False(sameText);
    }

    // Proves that of a duplicate key written to Input, the last value is kept: the read-back text has the meaning of the
    // object with only that value.
    [Fact]
    public async Task Input_DuplicateKey_KeepsLastValue()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        RefineOf(job).Input = """{"a":1,"a":3}""";
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        string? readBack = (await LoadRefineAsync(reader, jobId)).Input;

        bool lastValueKept = readBack is not null && JsonMeaning.AreEqual(readBack, """{"a":3}""");
        Assert.True(lastValueKept);
    }

    // Proves a C# null written to Input is read back as null and is SQL NULL in the column.
    [Fact]
    public async Task Input_CSharpNull_IsStoredAsSqlNull()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        RefineOf(job).Input = null;
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        string? readBack = (await LoadRefineAsync(reader, jobId)).Input;

        Assert.Null(readBack);
        Assert.True(await RefineInputIsNullAsync(jobId));
    }

    // Proves the four-character text null written to Input is stored as a JSON value, not as SQL NULL: it reads back as
    // the text null, the column is not NULL, and jsonb_typeof gives null.
    [Fact]
    public async Task Input_TextNull_IsStoredAsJsonNull()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        RefineOf(job).Input = "null";
        await using PromptToPixelsDbContext writer = PersistenceRows.CreateContext(ConnectionString);
        writer.Jobs.Add(job);
        await writer.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using PromptToPixelsDbContext reader = PersistenceRows.CreateContext(ConnectionString);
        string? readBack = (await LoadRefineAsync(reader, jobId)).Input;

        bool isTextNull = string.Equals(readBack, "null", StringComparison.Ordinal);
        Assert.True(isTextNull);
        Assert.False(await RefineInputIsNullAsync(jobId));
        Assert.Equal("null", await SchemaQuery.ScalarAsync<string>(
            ConnectionString,
            "SELECT jsonb_typeof(input) FROM job_stages WHERE job_id = @id AND stage_type = @stage",
            ("id", NpgsqlDbType.Uuid, jobId),
            ("stage", NpgsqlDbType.Text, "refine")));
    }

    // Proves a text that is not valid JSON is refused: a second context loads the stored refine stage, assigns the text
    // to Input, and saves. The save throws exactly DbUpdateException, its inner exception is a PostgresException with
    // SQLSTATE 22P02, and the column is still NULL, so the save stored nothing.
    [Theory]
    [InlineData("""{"a":""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task Input_InvalidJson_IsRefusedWith22P02(string text)
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        JobStage stage = await LoadRefineAsync(context, jobId);

        stage.Input = text;
        DbUpdateException refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Only the type and the SQLSTATE are compared, so a failure never prints an exception message.
        Assert.Equal(typeof(PostgresException), refusal.InnerException?.GetType());
        Assert.Equal("22P02", ((PostgresException)refusal.InnerException!).SqlState);
        Assert.True(await RefineInputIsNullAsync(jobId));
    }

    // Returns the refine stage of a job built in memory, compared by ordinal.
    private static JobStage RefineOf(Job job)
    {
        return job.JobStages.Single(stage => string.Equals(stage.StageType, "refine", StringComparison.Ordinal));
    }

    // Loads the stored refine stage of the job.
    private static Task<JobStage> LoadRefineAsync(PromptToPixelsDbContext context, Guid jobId)
    {
        return context.JobStages.SingleAsync(
            stage => stage.JobId == jobId && stage.StageType == "refine",
            TestContext.Current.CancellationToken);
    }

    // Sets the named jsonb property of the stage.
    private static void SetJson(JobStage stage, string column, string? value)
    {
        switch (column)
        {
            case "Input":
                stage.Input = value;
                break;
            case "Output":
                stage.Output = value;
                break;
            case "Metrics":
                stage.Metrics = value;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(column), column, "Unknown column.");
        }
    }

    // Returns the named jsonb property of the stage.
    private static string? GetJson(JobStage stage, string column)
    {
        return column switch
        {
            "Input" => stage.Input,
            "Output" => stage.Output,
            "Metrics" => stage.Metrics,
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, "Unknown column."),
        };
    }

    // Reads by SQL whether the refine stage's input column is SQL NULL.
    private Task<bool> RefineInputIsNullAsync(Guid jobId)
    {
        return SchemaQuery.ScalarAsync<bool>(
            ConnectionString,
            "SELECT input IS NULL FROM job_stages WHERE job_id = @id AND stage_type = @stage",
            ("id", NpgsqlDbType.Uuid, jobId),
            ("stage", NpgsqlDbType.Text, "refine"));
    }
}
