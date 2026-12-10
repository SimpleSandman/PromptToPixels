using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Gives a test class one scratch database of its own, created before its first test and dropped after its last.
/// </summary>
/// <remarks>
/// A class that needs a database names this type in <c>IClassFixture</c>. One database per class keeps classes from
/// disturbing each other and keeps every test away from the development database. When no connection string is set or
/// the server cannot be reached, <see cref="InitializeAsync"/> throws with a message that names the fix, and every test
/// of the class fails with it.
/// </remarks>
public sealed class ScratchDatabaseFixture : IAsyncLifetime
{
    /// <summary>The class's scratch database. Null until <see cref="InitializeAsync"/> has created it.</summary>
    public ScratchDatabase? Database { get; private set; }

    /// <summary>Creates the scratch database with the settings <see cref="TestDatabaseSettings.Read"/> returns.</summary>
    /// <returns>A task that completes when the database exists.</returns>
    public async ValueTask InitializeAsync()
    {
        Database = await TestDatabaseFactory.CreateAsync(TestDatabaseSettings.Read(), TestContext.Current.CancellationToken);
    }

    /// <summary>Drops the scratch database, when one was created.</summary>
    /// <returns>A task that completes when the database is dropped.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Database is not null)
        {
            await Database.DisposeAsync();
        }
    }
}
