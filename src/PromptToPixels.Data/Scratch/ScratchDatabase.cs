using Npgsql;

using PromptToPixels.Data.Schema;

namespace PromptToPixels.Data.Scratch;

/// <summary>
/// A scratch database: a database of its own on the server, made for one user such as a test class, and dropped when
/// that user is done with it.
/// </summary>
/// <remarks>
/// <para>
/// This class creates and drops databases. The only database it ever drops is one whose name has the scratch shape that
/// <see cref="ScratchDatabaseName"/> checks, and that check runs before any connection is opened. So the development
/// database and the server's own databases cannot be dropped through it. It needs a database user who may create
/// databases: <c>CREATE DATABASE</c> needs superuser power or the <c>CREATEDB</c> right.
/// </para>
/// <para>
/// The name is the only part of any SQL text here that is not a constant. Every command runs on a connection that is
/// opened and disposed in the same method, and no transaction is begun, because neither <c>CREATE DATABASE</c> nor
/// <c>DROP DATABASE</c> can run inside a transaction block.
/// </para>
/// <para>
/// It is a class and not a record, so that nothing prints its members by itself: <see cref="ConnectionString"/> holds
/// the password. <see cref="ToString"/> returns the name only, and no member writes a connection string to a message, a
/// log, or the console.
/// </para>
/// </remarks>
public sealed class ScratchDatabase : IAsyncDisposable
{
    // The connection string CreateAsync was given, which names the server's own database. DROP DATABASE cannot run while
    // connected to the database it drops, so the drop connects with this one.
    private readonly string _serverConnectionString;

    // Set by the first DisposeAsync, so that a second call does nothing.
    private bool _disposed;

    // Only CreateAsync makes an instance, after the database exists.
    private ScratchDatabase(string name, string connectionString, string serverConnectionString)
    {
        Name = name;
        ConnectionString = connectionString;
        _serverConnectionString = serverConnectionString;
    }

    /// <summary>The scratch database's name, of the shape that <see cref="ScratchDatabaseName"/> checks.</summary>
    public string Name { get; }

    /// <summary>
    /// The server connection string with only the database changed to <see cref="Name"/>. It keeps the host, the port,
    /// the user, and the password, so it is as secret as the server connection string.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>Creates a new scratch database on the server.</summary>
    /// <param name="serverConnectionString">
    /// A connection string for the server that names an existing database other than a scratch database. The user it
    /// names must be allowed to create databases.
    /// </param>
    /// <param name="cancellationToken">Cancels opening the connection and running the command.</param>
    /// <returns>The new scratch database. Dispose it to drop the database.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="serverConnectionString"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="serverConnectionString"/> is empty or only white space.
    /// </exception>
    public static async Task<ScratchDatabase> CreateAsync(string serverConnectionString, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverConnectionString);

        // Create cannot make a name that fails the check. The check stays because the name goes into SQL text, and every
        // name that does is checked in the same method.
        string name = ScratchDatabaseName.Create();
        ScratchDatabaseName.EnsureValid(name);

        // Built before the database is created, so a connection string the builder refuses fails before anything exists
        // on the server.
        NpgsqlConnectionStringBuilder builder = new(serverConnectionString) { Database = name };
        string connectionString = builder.ConnectionString;

        await ExecuteAsync(serverConnectionString, "CREATE DATABASE " + name, cancellationToken).ConfigureAwait(false);
        return new ScratchDatabase(name, connectionString, serverConnectionString);
    }

    /// <summary>
    /// Creates a new scratch database with <see cref="CreateAsync"/> and applies the embedded schema scripts to it.
    /// </summary>
    /// <param name="serverConnectionString">
    /// A connection string for the server that names an existing database other than a scratch database. The user it
    /// names must be allowed to create databases.
    /// </param>
    /// <param name="appliedAt">The time recorded in the journal for every script.</param>
    /// <param name="cancellationToken">Cancels creating the database and applying the scripts.</param>
    /// <returns>The new scratch database with the schema. Dispose it to drop the database.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="serverConnectionString"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="serverConnectionString"/> is empty or only white space.
    /// </exception>
    /// <exception cref="SchemaScriptException">A script could not be applied. The new database is dropped first.</exception>
    /// <remarks>
    /// The scripts are applied by <see cref="SchemaScriptRunner"/>, in its own connection and one transaction per script.
    /// When applying throws, the new database is dropped and the exception passes on, so no half-built database is left.
    /// </remarks>
    public static async Task<ScratchDatabase> CreateWithSchemaAsync(
        string serverConnectionString,
        DateTimeOffset appliedAt,
        CancellationToken cancellationToken)
    {
        // CreateAsync makes the argument check, so both methods refuse the same connection strings.
        ScratchDatabase database = await CreateAsync(serverConnectionString, cancellationToken).ConfigureAwait(false);
        try
        {
            await SchemaScriptRunner
                .ApplyAsync(database.ConnectionString, EmbeddedSchemaScripts.Load(), appliedAt, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await database.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return database;
    }

    /// <summary>
    /// Drops a scratch database by name. A name of the scratch shape that names no database is not an error.
    /// </summary>
    /// <param name="serverConnectionString">
    /// A connection string for the server that names an existing database other than the one to drop.
    /// </param>
    /// <param name="name">The name of the scratch database to drop.</param>
    /// <param name="cancellationToken">Cancels opening the connection and running the command.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> does not have the scratch shape, and the exception names it. This is checked before the
    /// connection string. Also thrown, naming <paramref name="serverConnectionString"/>, when that is empty or only
    /// white space.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="name"/> has the scratch shape and <paramref name="serverConnectionString"/> is null.
    /// </exception>
    public static async Task DropAsync(string serverConnectionString, string name, CancellationToken cancellationToken)
    {
        // The name is checked first, before any other argument and before a connection is opened. This order is the
        // guard: a name of any other shape is refused without the server ever being asked.
        ScratchDatabaseName.EnsureValid(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverConnectionString);

        // IF EXISTS makes a missing database not an error. FORCE makes the drop try to end the connections still open to
        // the database, such as one a caller forgot to close, which would otherwise make the drop fail.
        await ExecuteAsync(serverConnectionString, "DROP DATABASE IF EXISTS " + name + " WITH (FORCE)", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Drops this scratch database, through the same code as <see cref="DropAsync"/>, with no cancellation. A second
    /// call does nothing.
    /// </summary>
    /// <returns>A task that completes when the database is dropped.</returns>
    public async ValueTask DisposeAsync()
    {
        // The flag is set before the drop, so a second call does nothing even when the first one threw. A database left
        // behind that way keeps its scratch name and can be dropped by hand.
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await DropAsync(_serverConnectionString, Name, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Returns <see cref="Name"/>, and never a connection string.</summary>
    /// <returns>The scratch database's name.</returns>
    public override string ToString()
    {
        return Name;
    }

    // Opens a connection, runs one command with no transaction, and disposes both before returning, also when the
    // command throws.
    private static async Task ExecuteAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        NpgsqlConnection connection = new(connectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            NpgsqlCommand command = new(sql, connection);
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
