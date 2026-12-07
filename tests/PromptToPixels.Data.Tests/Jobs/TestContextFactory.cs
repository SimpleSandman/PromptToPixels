using Microsoft.EntityFrameworkCore;

using PromptToPixels.Data.Tests.Persistence;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// A context factory for the repository tests: each call returns a new context on one connection string, and
/// <see cref="Created"/> counts the contexts made.
/// </summary>
/// <remarks>
/// The count lets a test show how many contexts a repository call asked for, and that a refused call asked for none.
/// The factory keeps the connection string, which can hold a password, so <see cref="ToString"/> returns a fixed text
/// and a factory can never print it.
/// </remarks>
/// <param name="connectionString">The database every context works on.</param>
public sealed class TestContextFactory(string connectionString) : IDbContextFactory<PromptToPixelsDbContext>
{
    /// <summary>How many contexts this factory has made so far.</summary>
    public int Created { get; private set; }

    /// <summary>Makes a new context and counts it.</summary>
    /// <returns>A new context from <see cref="PersistenceRows.CreateContext"/>. The caller disposes it.</returns>
    public PromptToPixelsDbContext CreateDbContext()
    {
        Created++;
        return PersistenceRows.CreateContext(connectionString);
    }

    /// <summary>
    /// Makes a new context and counts it, as <see cref="CreateDbContext"/> does. Declared here, so a call through the
    /// interface is counted too.
    /// </summary>
    /// <param name="cancellationToken">Not used: the context is made at once.</param>
    /// <returns>A completed task with a new context. The caller disposes it.</returns>
    public Task<PromptToPixelsDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(CreateDbContext());
    }

    /// <summary>A fixed text that holds nothing of the connection string.</summary>
    /// <returns>The text <c>TestContextFactory</c>.</returns>
    public override string ToString()
    {
        return "TestContextFactory";
    }
}
