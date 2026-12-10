using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>A job repository whose every call throws, with a marker text in the exception, for the 500 tests.</summary>
/// <remarks>
/// Written by hand, with no mocking package. The marker is a text that no other file of the solution holds, so a test
/// can show that the 500 body holds nothing of the exception.
/// </remarks>
public sealed class ThrowingJobRepository : IJobRepository
{
    /// <summary>The text inside every exception this repository throws.</summary>
    public const string Marker = "ThrowingRepositoryMarkerQuokka";

    /// <summary>Throws <see cref="InvalidOperationException"/> whose message is <see cref="Marker"/>.</summary>
    /// <param name="job">Not used.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>Never returns.</returns>
    public Task AddAsync(Job job, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException(Marker);
    }

    /// <summary>
    /// Throws <see cref="StoredJobException"/> for the id, whose inner exception's message is <see cref="Marker"/>.
    /// </summary>
    /// <param name="id">The id the exception names.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>Never returns.</returns>
    public Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        throw new StoredJobException(id, new InvalidOperationException(Marker));
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> whose message is <see cref="Marker"/>.</summary>
    /// <param name="job">Not used.</param>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>Never returns.</returns>
    public Task SaveAsync(Job job, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException(Marker);
    }
}
