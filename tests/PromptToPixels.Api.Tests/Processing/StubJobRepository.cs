using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// A job repository that stores nothing: it hands out one given job for any id and counts the adds and saves it gets.
/// </summary>
/// <remarks>
/// Written by hand, with no mocking package. It lets a test give the processor a rebuilt job in a state the job's rules
/// cannot reach, which the real repository would store and load as well, and show that no save happened. It never calls
/// <see cref="Job.MarkSaved(ConcurrencyToken)"/>, so a job it gets keeps its token and its pending entries.
/// </remarks>
public sealed class StubJobRepository : IJobRepository
{
    // The job every load returns.
    private readonly Job _job;

    /// <summary>Creates a stub that returns the given job for every id.</summary>
    /// <param name="job">The job every load returns.</param>
    public StubJobRepository(Job job)
    {
        _job = job;
    }

    /// <summary>How many times <see cref="AddAsync"/> was called.</summary>
    public int AddCalls { get; private set; }

    /// <summary>How many times <see cref="SaveAsync"/> was called.</summary>
    public int SaveCalls { get; private set; }

    /// <summary>The job of the latest <see cref="AddAsync"/> call, or null when there was none.</summary>
    public Job? LastAdded { get; private set; }

    /// <summary>The job of the latest <see cref="SaveAsync"/> call, or null when there was none.</summary>
    public Job? LastSaved { get; private set; }

    /// <summary>Counts the call and keeps the job. Stores nothing.</summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task AddAsync(Job job, CancellationToken cancellationToken)
    {
        AddCalls++;
        LastAdded = job;
        return Task.CompletedTask;
    }

    /// <summary>Returns the given job, whatever the id.</summary>
    /// <param name="id">Not used.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The job given to the constructor.</returns>
    public Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult<Job?>(_job);
    }

    /// <summary>Counts the call and keeps the job. Stores nothing.</summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task SaveAsync(Job job, CancellationToken cancellationToken)
    {
        SaveCalls++;
        LastSaved = job;
        return Task.CompletedTask;
    }
}
