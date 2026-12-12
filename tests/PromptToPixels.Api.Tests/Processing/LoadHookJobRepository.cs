using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Tests.Processing;

/// <summary>
/// A job repository around another one that counts loads and runs a test's action right after the first load.
/// </summary>
/// <remarks>
/// Written by hand, with no mocking package. The action runs after the inner repository returned the job and before the
/// caller gets it, so a test can act as a second writer between a load and the caller's first save. The load count shows
/// how often the caller loaded. Adds and saves go to the inner repository unchanged.
/// </remarks>
public sealed class LoadHookJobRepository : IJobRepository
{
    // The repository that does the work.
    private readonly IJobRepository _inner;

    // Runs once, with the job of the first load.
    private readonly Func<Job?, Task> _afterFirstLoad;

    /// <summary>Creates a repository around another one, with an action for the first load.</summary>
    /// <param name="inner">The repository that loads, adds, and saves.</param>
    /// <param name="afterFirstLoad">Runs after the first load, with the loaded job or null.</param>
    public LoadHookJobRepository(IJobRepository inner, Func<Job?, Task> afterFirstLoad)
    {
        _inner = inner;
        _afterFirstLoad = afterFirstLoad;
    }

    /// <summary>How many loads completed.</summary>
    public int LoadCount { get; private set; }

    /// <summary>Passes the job on to the inner repository.</summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">Passed on.</param>
    /// <returns>The inner repository's task.</returns>
    public Task AddAsync(Job job, CancellationToken cancellationToken)
    {
        return _inner.AddAsync(job, cancellationToken);
    }

    /// <summary>
    /// Loads through the inner repository, raises <see cref="LoadCount"/>, runs the action on the first load only, and
    /// returns the loaded job.
    /// </summary>
    /// <param name="id">The job's id.</param>
    /// <param name="cancellationToken">Passed on.</param>
    /// <returns>The inner repository's job, or null.</returns>
    public async Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        Job? job = await _inner.GetAsync(id, cancellationToken);
        LoadCount++;
        if (LoadCount == 1)
        {
            await _afterFirstLoad(job);
        }

        return job;
    }

    /// <summary>Passes the job on to the inner repository.</summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">Passed on.</param>
    /// <returns>The inner repository's task.</returns>
    public Task SaveAsync(Job job, CancellationToken cancellationToken)
    {
        return _inner.SaveAsync(job, cancellationToken);
    }
}
