using System.Globalization;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using Npgsql;

using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests what the concurrency token Job.Xmin holds around a save: after an insert, a load, and an update, after a save
/// in which no value changed, and inside a transaction, with EF Core and with plain Npgsql.
/// </summary>
/// <remarks>
/// Interview angle: a row version the application does not write. PostgreSQL sets xmin itself, so the questions are
/// when it changes and whether the entity holds the value the row has now. Every test compares the entity's value with
/// a read by SQL on a connection of its own, so a value that lives only in a context's memory cannot pass. Two tests
/// record behavior that no documentation page describes: a save after a property was assigned the value it already
/// had, and two saves of one context inside one transaction. Their comments say what was observed and on which
/// versions.
/// </remarks>
public class JobTokenSaveTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves that after a new job is added and saved, the entity's Xmin is not 0 and equals the row's xmin read by SQL,
    // so the value set by the insert is read back into the entity.
    [Fact]
    public async Task SaveChanges_NewJob_ReadsBackXmin()
    {
        Guid jobId = Guid.NewGuid();
        Job job = PersistenceRows.NewJob(jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        context.Jobs.Add(job);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(0u, job.Xmin);
        Assert.Equal(await PersistenceRows.ReadXminAsync(ConnectionString, jobId), job.Xmin);
    }

    // Proves a second context that loads a stored job gets an Xmin equal to the row's xmin read by SQL.
    [Fact]
    public async Task Load_StoredJob_HoldsRowXmin()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        Job job = await LoadJobAsync(context, jobId);

        Assert.Equal(await PersistenceRows.ReadXminAsync(ConnectionString, jobId), job.Xmin);
    }

    // Proves that after the status of a loaded job is changed to running and saved, the entity's Xmin equals the row's
    // xmin read by SQL and differs from its value before the save, so the update's new value is read back.
    [Fact]
    public async Task SaveChanges_StatusChanged_ReadsBackNewXmin()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);
        uint before = job.Xmin;

        job.Status = "running";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(await PersistenceRows.ReadXminAsync(ConnectionString, jobId), job.Xmin);
        Assert.NotEqual(before, job.Xmin);
    }

    // Proves the same context can save a second change of the job, to succeeded, with no exception, and that Xmin then
    // moves again. The second update can only match the row if the context compares with the value it read back after
    // the first save.
    [Fact]
    public async Task SaveChanges_SecondChangeInSameContext_Succeeds()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);
        job.Status = "running";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        uint afterFirstSave = job.Xmin;

        job.Status = "succeeded";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(afterFirstSave, job.Xmin);
    }

    // Proves what a save does after UpdatedAt of a loaded job is assigned the value it already holds. Observed on
    // 2026-12-05 with EF Core 10.0.15, Npgsql 10.0.4, and PostgreSQL 18, and not documented: SaveChangesAsync returned
    // 0 and the row's xmin did not move, so the row was not updated. The other possible result, a save of one row that
    // moves xmin, was not seen.
    [Fact]
    public async Task SaveChanges_SameValueAssigned_SendsNoUpdate()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);

        // The value goes through a local, so the assignment is not written as a property assigned to itself.
        DateTime current = job.UpdatedAt;
        job.UpdatedAt = current;
        int written = await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, written);
        Assert.Equal(before, await PersistenceRows.ReadXminAsync(ConnectionString, jobId));
    }

    // Proves that marking UpdatedAt of a loaded job as modified, with no value changed, makes the save update the job
    // row: SaveChangesAsync returns 1, the row's xmin moves, and the entity's Xmin equals the new value.
    [Fact]
    public async Task SaveChanges_PropertyMarkedModified_MovesXmin()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);

        context.Entry(job).Property(entity => entity.UpdatedAt).IsModified = true;
        int written = await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        uint after = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);

        Assert.Equal(1, written);
        Assert.NotEqual(before, after);
        Assert.Equal(after, job.Xmin);
    }

    // Proves, with Npgsql and no EF Core, that two updates of the job row inside one transaction, with no savepoint
    // between them, leave the same xmin, and that it differs from the value before the transaction. One connection runs
    // all four statements in one transaction, and the transaction is committed before the assertions.
    [Fact]
    public async Task Update_TwiceInOneTransactionWithoutSavepoint_KeepsOneXmin()
    {
        Guid jobId = Guid.NewGuid();
        await SchemaRow.Job(jobId).InsertAsync(ConnectionString);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);

        await using NpgsqlConnection connection = new(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlTransaction transaction =
            await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await SetStatusAsync(connection, transaction, jobId, "running");
        uint first = await ReadXminAsync(connection, transaction, jobId);
        await SetStatusAsync(connection, transaction, jobId, "succeeded");
        uint second = await ReadXminAsync(connection, transaction, jobId);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(first, second);
        Assert.NotEqual(before, first);
    }

    // Proves what two saves of one context inside one transaction do to the token. In every outcome no exception is
    // thrown, the first save moves xmin, and the row holds the value of the second save after the commit. Observed on
    // 2026-12-05 with EF Core 10.0.15, Npgsql 10.0.4, and PostgreSQL 18, and not documented: the two values the entity
    // held after the two saves differ. The other possible result, one value for both saves, was not seen.
    [Fact]
    public async Task SaveChanges_TwiceInOneTransaction_GivesTwoXminValues()
    {
        Guid jobId = Guid.NewGuid();
        await PersistenceRows.StoreJobAsync(ConnectionString, jobId);
        await using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);
        Job job = await LoadJobAsync(context, jobId);
        uint before = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);

        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        job.Status = "running";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        uint first = job.Xmin;
        job.Status = "succeeded";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        uint second = job.Xmin;
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        uint afterCommit = await PersistenceRows.ReadXminAsync(ConnectionString, jobId);

        Assert.NotEqual(before, first);
        Assert.Equal(second, afterCommit);
        Assert.NotEqual(first, second);
    }

    // Loads the job with the given id, without its stages.
    private static Task<Job> LoadJobAsync(PromptToPixelsDbContext context, Guid jobId)
    {
        return context.Jobs.SingleAsync(job => job.Id == jobId, TestContext.Current.CancellationToken);
    }

    // Sets the job's status with one UPDATE on the given connection, inside the given transaction.
    private static async Task SetStatusAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid jobId,
        string status)
    {
        await using NpgsqlCommand command = new("UPDATE jobs SET status = @status WHERE id = @id", connection, transaction);
        command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = status });
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = jobId });
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    // Reads the job row's xmin on the given connection, inside the given transaction.
    private static async Task<uint> ReadXminAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid jobId)
    {
        await using NpgsqlCommand command = new("SELECT xmin::text FROM jobs WHERE id = @id", connection, transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = jobId });
        object? scalar = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return uint.Parse((string)scalar!, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
