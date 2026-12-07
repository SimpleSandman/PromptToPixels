namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// Stores and loads jobs: the port through which code outside the domain model keeps a <see cref="Job"/>, with its
/// three stages and the entries it recorded.
/// </summary>
/// <remarks>
/// <para>
/// The interface is declared here, in the domain model, and its implementation lives in a persistence project that
/// references this one. So the job and its rules know nothing about how they are stored, and a test of the rules needs
/// no database. Microsoft's page "Design the infrastructure persistence layer" describes this layering: the interfaces
/// are defined in the domain model, and their implementations are persistence-specific adapters defined elsewhere.
/// https://learn.microsoft.com/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design
/// </para>
/// <para>
/// <see cref="AddAsync"/> and <see cref="SaveAsync"/> give the job the token of their save with
/// <see cref="Job.MarkSaved(ConcurrencyToken)"/>, and <see cref="GetAsync"/> returns a job that carries the token of the
/// latest save. <see cref="SaveAsync"/> stores a change only while the stored job still has the token this job carries.
/// When another save came first, or the stored job was removed, it stores nothing and throws
/// <see cref="JobConcurrencyException"/>. The caller then loads the job again and decides whether to make its change
/// once more.
/// </para>
/// <para>
/// A call that succeeds leaves the job with its new token and an empty <see cref="Job.PendingEvents"/>. A call that
/// throws leaves the job unchanged: its token and its pending entries stay as they were.
/// </para>
/// </remarks>
public interface IJobRepository
{
    /// <summary>Stores a job that was never stored, with its three stages and its pending entries.</summary>
    /// <param name="job">The job. It must have no token, as a job from <see cref="Job.Create"/> has none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the job is stored and holds its new token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="job"/> has a token, so it was stored before.</exception>
    Task AddAsync(Job job, CancellationToken cancellationToken);

    /// <summary>Loads the job with the given id.</summary>
    /// <param name="id">The job's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// The job, carrying the token of its latest save and no pending entries, or null when no job has the id.
    /// </returns>
    Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stores the changes of a job that was stored before, and its pending entries.</summary>
    /// <param name="job">The job. It must have a token, from an add, a load, or an earlier save.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the changes are stored and the job holds its new token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="job"/> has no token, so it was never stored.</exception>
    /// <exception cref="JobConcurrencyException">
    /// The stored job was changed or removed after <paramref name="job"/> was loaded or last saved. Nothing of this save
    /// is stored.
    /// </exception>
    Task SaveAsync(Job job, CancellationToken cancellationToken);
}
