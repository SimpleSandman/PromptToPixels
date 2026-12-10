using System.Globalization;

using Microsoft.EntityFrameworkCore;

using NpgsqlTypes;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Schema;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Builds the contexts and entities of the persistence tests, stores a job through EF Core, and reads or moves a job
/// row's <c>xmin</c> by SQL, without EF Core.
/// </summary>
/// <remarks>
/// <para>
/// The entities hold the same values as the valid rows of <see cref="SchemaRow"/>: a queued job with the prompt
/// <c>a lighthouse on a cliff at sunset</c>, the seed 42, the workflow name <c>text-to-image</c>, and the fixed time,
/// and three pending stages. Statuses and stage types are the stored lower-case texts, written as literals, because these
/// helpers build the stored rows directly, below the mapping to the Domain enums.
/// </para>
/// <para>
/// The SQL helpers go through <see cref="SchemaQuery"/>, so each call opens a connection of its own and every value is
/// a parameter with its type set. What they return comes from the database, never from a context's memory.
/// </para>
/// </remarks>
public static class PersistenceRows
{
    /// <summary>Builds a context the way application code would: options from a builder with UseNpgsql.</summary>
    /// <param name="connectionString">The database the context works on.</param>
    /// <returns>A new context. The caller disposes it.</returns>
    public static PromptToPixelsDbContext CreateContext(string connectionString)
    {
        DbContextOptionsBuilder<PromptToPixelsDbContext> builder = new();
        builder.UseNpgsql(connectionString);
        return new PromptToPixelsDbContext(builder.Options);
    }

    /// <summary>A new queued job with the given id and its three pending stages, not yet tracked by any context.</summary>
    /// <param name="id">The job's id, new for each test.</param>
    /// <returns>
    /// The job of <see cref="NewJobWithoutStages"/>, with <c>refine</c> at sequence 1, <c>generate</c> at 2, and
    /// <c>caption</c> at 3 in <see cref="Job.JobStages"/>, in that order.
    /// </returns>
    public static Job NewJob(Guid id)
    {
        Job job = NewJobWithoutStages(id);
        job.JobStages.Add(NewStage(id, "refine", 1));
        job.JobStages.Add(NewStage(id, "generate", 2));
        job.JobStages.Add(NewStage(id, "caption", 3));
        return job;
    }

    /// <summary>A new queued job with the given id and no stage, not yet tracked by any context.</summary>
    /// <param name="id">The job's id, new for each test, or the id of a stored job for an entity that is attached.</param>
    /// <returns>
    /// A job with both times at the fixed time in UTC, <c>RequestedBy</c> and <c>CompletedAt</c> null, <c>Xmin</c> left
    /// at 0, and an empty list of stages.
    /// </returns>
    public static Job NewJobWithoutStages(Guid id)
    {
        return new Job
        {
            Id = id,
            Status = "queued",
            OriginalPrompt = "a lighthouse on a cliff at sunset",
            Seed = 42,
            WorkflowName = "text-to-image",
            RequestedBy = null,
            CreatedAt = FixedTime.Value.UtcDateTime,
            UpdatedAt = FixedTime.Value.UtcDateTime,
            CompletedAt = null,
        };
    }

    /// <summary>Stores the job of <see cref="NewJob"/> with its three stages, through a context of its own.</summary>
    /// <param name="connectionString">The database to store the job in.</param>
    /// <param name="jobId">The job's id, new for each test.</param>
    /// <returns>A task that completes when the save has finished and the context is disposed.</returns>
    public static async Task StoreJobAsync(string connectionString, Guid jobId)
    {
        await using PromptToPixelsDbContext context = CreateContext(connectionString);
        context.Jobs.Add(NewJob(jobId));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Reads the job row's <c>xmin</c> by SQL, on a connection of its own.</summary>
    /// <param name="connectionString">The database to ask.</param>
    /// <param name="jobId">The id of a stored job.</param>
    /// <returns>The value the database gives as digits, parsed with the invariant culture.</returns>
    public static async Task<uint> ReadXminAsync(string connectionString, Guid jobId)
    {
        string text = await SchemaQuery.ScalarAsync<string>(
            connectionString,
            "SELECT xmin::text FROM jobs WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
        return uint.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Updates the job row by SQL without changing any value, so that its <c>xmin</c> moves with no EF Core involved.
    /// </summary>
    /// <param name="connectionString">The database to change.</param>
    /// <param name="jobId">The id of the job to touch.</param>
    /// <returns>The number of rows changed: 1 for a stored job, 0 for an id that no job has.</returns>
    public static Task<int> TouchJobBySqlAsync(string connectionString, Guid jobId)
    {
        return SchemaQuery.ExecuteAsync(
            connectionString,
            "UPDATE jobs SET updated_at = updated_at WHERE id = @id",
            ("id", NpgsqlDbType.Uuid, jobId));
    }

    // A pending stage of the given job with no attempt, and every optional value left null. The job id is set here, so
    // the stage is complete before a context tracks it.
    private static JobStage NewStage(Guid jobId, string stageType, int sequence)
    {
        return new JobStage
        {
            JobId = jobId,
            StageType = stageType,
            Sequence = sequence,
            Status = "pending",
            AttemptCount = 0,
        };
    }
}
