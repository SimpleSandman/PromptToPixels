using Npgsql;

using PromptToPixels.Data.Scratch;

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
}
