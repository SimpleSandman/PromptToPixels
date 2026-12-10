using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Gives a test class one scratch database of its own with the schema applied, created before its first test and
/// dropped after its last.
/// </summary>
/// <remarks>
/// A class that tests the tables names this type in <c>IClassFixture</c>, and a class that needs an empty database
/// names <see cref="ScratchDatabaseFixture"/>. When no connection string is set or the server cannot be reached,
/// <see cref="InitializeAsync"/> throws with a message that names the fix, and every test of the class fails with it.
/// </remarks>
public sealed class SchemaDatabaseFixture : IAsyncLifetime
{
    /// <summary>The class's scratch database. Null until <see cref="InitializeAsync"/> has created it.</summary>
    public ScratchDatabase? Database { get; private set; }

    /// <summary>
    /// Creates the scratch database with the schema, with the settings <see cref="TestDatabaseSettings.Read"/> returns.
    /// </summary>
    /// <returns>A task that completes when the database exists and the scripts are applied.</returns>
    public async ValueTask InitializeAsync()
    {
        Database = await TestDatabaseFactory.CreateWithSchemaAsync(
            TestDatabaseSettings.Read(),
            TestContext.Current.CancellationToken);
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
