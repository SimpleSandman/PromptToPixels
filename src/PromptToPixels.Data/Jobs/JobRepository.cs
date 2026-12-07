using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using PromptToPixels.Domain.Jobs;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;
using StoredJob = PromptToPixels.Data.Persistence.Job;
using StoredJobEvent = PromptToPixels.Data.Persistence.JobEvent;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// Stores and loads jobs with EF Core: the implementation of <see cref="IJobRepository"/> on the generated model.
/// </summary>
/// <remarks>
/// <para>
/// Each call asks the factory for a context of its own and holds it with <c>await using</c>, so no context, entity, or
/// transaction lives from one call to the next. A context made by the factory is not managed by a service provider, so
/// the code that made it disposes it.
/// </para>
/// <para>
/// A call that writes begins one transaction on its context, before its first <c>SaveChangesAsync</c>, and commits it
/// once. The first save stores the job row and the stage rows. Then each pending entry is added and saved on its own,
/// in the order the job recorded it, so the entry rows get their ids in that order. When several entry rows went into
/// one save, the entries about the job were observed to be stored before the entries about a stage. That order was
/// observed, not documented or guaranteed, so the entries are saved one at a time. When any statement fails, the
/// transaction is disposed without a commit, so nothing of the call is stored, and the job keeps its token and its
/// pending entries, because <see cref="Job.MarkSaved(ConcurrencyToken)"/> is called only after the commit.
/// </para>
/// <para>
/// The token is the job row's <c>xmin</c>. A save loads the rows first, copies the values that can change onto them,
/// and replaces the original value of <c>Xmin</c> with the token the job carries, so the update compares the stored row
/// with the token of this job and not with the value just loaded. Every save also marks <c>UpdatedAt</c> as modified,
/// so the job row is updated and its <c>xmin</c> moves even when only stage rows changed. That is what makes the token
/// guard the stage rows too. The new token is read from the job row after the first save, which is the last statement
/// that writes the job row.
/// </para>
/// <para>
/// The update time comes from the clock, read once in each call that writes, because the job has no such value. Every
/// exception other than a conflict, unreadable rows, and the argument checks passes through unchanged: a
/// <c>DbUpdateException</c> that is not a conflict, a failed connection, and a cancellation.
/// </para>
/// </remarks>
public sealed class JobRepository : IJobRepository
{
    // Makes a new context for each call.
    private readonly IDbContextFactory<PromptToPixelsDbContext> _contextFactory;

    // The clock that gives each add and save its update time.
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a repository that makes its contexts with the given factory and reads the given clock.</summary>
    /// <param name="contextFactory">Makes a new context for each call.</param>
    /// <param name="timeProvider">The clock that gives the update time of each add and save.</param>
    /// <exception cref="ArgumentNullException">An argument is null. The exception names it.</exception>
    public JobRepository(IDbContextFactory<PromptToPixelsDbContext> contextFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _contextFactory = contextFactory;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public async Task AddAsync(Job job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        // Checked before any context is made: a job with a token was stored before.
        if (job.ConcurrencyToken is not null)
        {
            throw new InvalidOperationException("The job was stored before, so it cannot be added again. Save it instead.");
        }

        // One read of the clock for the whole call.
        DateTime updatedAt = StoredTime.ToStored(_timeProvider.GetUtcNow());
        StoredJob row = JobMapping.ToNewRows(job, updatedAt);

        // Built before MarkSaved, which empties the job's list.
        IReadOnlyList<StoredJobEvent> entryRows = JobMapping.ToEntryRows(job.Id, job.PendingEvents);

        ConcurrencyToken token;

        // A context of its own for this one call.
        PromptToPixelsDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            // The one transaction of the call, begun before the first save. Disposed without a commit, it stores nothing.
            IDbContextTransaction transaction =
                await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                // The first save: adding the job row adds its three stage rows with it.
                context.Jobs.Add(row);
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                // After the insert, Xmin holds the new row's xmin. No later statement of the call writes the job row.
                token = new ConcurrencyToken(row.Xmin);

                await SaveEntriesInOrderAsync(context, entryRows, cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        // Only after the commit, so a call that failed leaves the job as it was.
        job.MarkSaved(token);
    }

    /// <inheritdoc/>
    public async Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        StoredJob? row;
        PromptToPixelsDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            // One no-tracking query for the job row and its stage rows, with no transaction of its own. Event rows are
            // not loaded, so a loaded job has no pending entries.
            row = await context.Jobs
                .AsNoTracking()
                .Include(stored => stored.JobStages)
                .SingleOrDefaultAsync(stored => stored.Id == id, cancellationToken)
                .ConfigureAwait(false);
        }

        if (row is null)
        {
            return null;
        }

        // Only the two steps that read the rows are inside the try, so no database error is caught here.
        try
        {
            return Job.Restore(JobMapping.ToSnapshot(row));
        }
        catch (InvalidOperationException unreadable)
        {
            // A text or a time that the mapping does not know.
            throw new StoredJobException(id, unreadable);
        }
        catch (ArgumentException refused)
        {
            // Restore refused the snapshot, for example a stage list without exactly one stage of each type.
            throw new StoredJobException(id, refused);
        }
    }

    /// <inheritdoc/>
    public async Task SaveAsync(Job job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        // Checked before any context is made: a job with no token was never stored.
        ConcurrencyToken token = job.ConcurrencyToken
            ?? throw new InvalidOperationException("The job was never stored, so it cannot be saved. Add it first.");

        // One read of the clock for the whole call.
        DateTime updatedAt = StoredTime.ToStored(_timeProvider.GetUtcNow());

        // Built before MarkSaved, which empties the job's list.
        IReadOnlyList<StoredJobEvent> entryRows = JobMapping.ToEntryRows(job.Id, job.PendingEvents);

        ConcurrencyToken savedToken;

        // A context of its own for this one call.
        PromptToPixelsDbContext context =
            await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            // One tracking query, so EF Core sends only the values that differ from the loaded ones.
            StoredJob? row = await context.Jobs
                .Include(stored => stored.JobStages)
                .SingleOrDefaultAsync(stored => stored.Id == job.Id, cancellationToken)
                .ConfigureAwait(false);

            // The job row is gone: another call removed the job after this one was loaded, which is a lost race too.
            if (row is null)
            {
                throw new JobConcurrencyException(job.Id, innerException: null);
            }

            try
            {
                JobMapping.Apply(job, row, updatedAt);
            }
            catch (InvalidOperationException unreadable)
            {
                // The stored stage rows are not one of each of the job's stages.
                throw new StoredJobException(job.Id, unreadable);
            }

            // The update compares the row with the token the job carries, not with the value just loaded.
            context.Entry(row).Property(stored => stored.Xmin).OriginalValue = token.Value;

            // Forces an update of the job row on every save, also when none of its values changed, so its xmin moves and
            // the token also guards the stage rows.
            context.Entry(row).Property(stored => stored.UpdatedAt).IsModified = true;

            // The one transaction of the call, begun before the first save. Disposed without a commit, it stores nothing.
            IDbContextTransaction transaction =
                await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                // The first save writes the job row and the changed stage rows. It is the only save that can meet a
                // conflict, so the catch is around it alone.
                try
                {
                    await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (DbUpdateConcurrencyException conflict)
                {
                    // The update matched no row: the stored job changed or was removed after this job was loaded.
                    throw new JobConcurrencyException(job.Id, conflict);
                }

                // After the update, Xmin holds the row's new xmin. No later statement of the call writes the job row.
                savedToken = new ConcurrencyToken(row.Xmin);

                await SaveEntriesInOrderAsync(context, entryRows, cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        // Only after the commit, so a call that failed leaves the job as it was.
        job.MarkSaved(savedToken);
    }

    // Adds and saves the entry rows one at a time, in the order given, so each row gets its id after the one before it.
    // Entry rows are only ever added, never updated or removed.
    private static async Task SaveEntriesInOrderAsync(
        PromptToPixelsDbContext context,
        IReadOnlyList<StoredJobEvent> entryRows,
        CancellationToken cancellationToken)
    {
        foreach (StoredJobEvent entryRow in entryRows)
        {
            context.JobEvents.Add(entryRow);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
