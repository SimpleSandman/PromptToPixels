using Npgsql;

using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.Tests.Schema;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Creates a scratch database for a test, and turns a failure to reach the server into a message that names the fix.
/// </summary>
/// <remarks>
/// The message names where the connection string came from and the two likely causes, and never the connection string
/// itself. The original exception is kept as the inner exception.
/// </remarks>
public static class TestDatabase
{
    /// <summary>Creates a scratch database on the server the settings name.</summary>
    /// <param name="settings">The connection string for the server, and where it came from.</param>
    /// <param name="cancellationToken">Cancels opening the connection and running the command.</param>
    /// <returns>The new scratch database. Dispose it to drop the database.</returns>
    /// <exception cref="InvalidOperationException">
    /// Npgsql threw an <see cref="NpgsqlException"/>, or a type derived from it. The message is
    /// <see cref="TestDatabaseSettings.CannotConnectMessage"/> for the settings' source, and the inner exception is the
    /// one Npgsql threw.
    /// </exception>
    public static async Task<ScratchDatabase> CreateAsync(TestDatabaseSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            return await ScratchDatabase.CreateAsync(settings.ConnectionString, cancellationToken);
        }
        catch (NpgsqlException caught)
        {
            throw new InvalidOperationException(TestDatabaseSettings.CannotConnectMessage(settings.Source), caught);
        }
    }

    /// <summary>
    /// Creates a scratch database on the server the settings name and applies the embedded schema scripts to it, with
    /// <see cref="FixedTime.Value"/> as the time in the journal.
    /// </summary>
    /// <param name="settings">The connection string for the server, and where it came from.</param>
    /// <param name="cancellationToken">Cancels creating the database and applying the scripts.</param>
    /// <returns>The new scratch database with the schema. Dispose it to drop the database.</returns>
    /// <exception cref="InvalidOperationException">
    /// Npgsql threw an <see cref="NpgsqlException"/>, or a type derived from it. The message is the same as for
    /// <see cref="CreateAsync"/>, and the inner exception is the one Npgsql threw. A failed script throws its own
    /// exception instead, which is not an <see cref="NpgsqlException"/> and passes through.
    /// </exception>
    public static async Task<ScratchDatabase> CreateWithSchemaAsync(
        TestDatabaseSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ScratchDatabase.CreateWithSchemaAsync(settings.ConnectionString, FixedTime.Value, cancellationToken);
        }
        catch (NpgsqlException caught)
        {
            throw new InvalidOperationException(TestDatabaseSettings.CannotConnectMessage(settings.Source), caught);
        }
    }
}
