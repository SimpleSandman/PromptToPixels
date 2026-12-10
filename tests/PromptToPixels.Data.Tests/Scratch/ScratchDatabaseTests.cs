using System.Globalization;

using Npgsql;

using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests ScratchDatabase and TestDatabaseFactory against the local Postgres: the fixture's own database, the connection string
/// it hands out, the server version, creating and dropping databases, and the message for a wrong password.
/// </summary>
/// <remarks>
/// Interview angle: integration tests that clean up after themselves and fail loudly. The class gets one scratch
/// database through its fixture, and the tests that need another create it with <c>await using</c>, so it is dropped
/// even when an assertion fails. Whether a database exists is asked of the server's catalog, not assumed. With no
/// connection string or no server, every test here fails with a message that names the fix, instead of being skipped.
/// The wrong-password test also checks that neither password reaches the exception text, and every comparison that
/// touches a secret is stored in a local bool first, because a failed equality or contains assertion prints its
/// arguments.
/// </remarks>
public class ScratchDatabaseTests(ScratchDatabaseFixture fixture) : IClassFixture<ScratchDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private ScratchDatabase FixtureDatabase => fixture.Database!;

    // Proves the fixture created a database with a name of the scratch shape, and that the server's catalog lists it.
    [Fact]
    public async Task Fixture_Database_HasScratchNameAndExists()
    {
        string name = FixtureDatabase.Name;

        Assert.True(ScratchDatabaseName.IsValid(name));
        Assert.Equal(1L, await CountDatabasesNamedAsync(ServerConnectionString(), name));
    }

    // Proves the fixture's connection string leads to the fixture's own database, not to the development database.
    [Fact]
    public async Task ConnectionString_OpenedConnection_ReportsFixtureName()
    {
        string currentDatabase = await ScalarTextAsync(FixtureDatabase.ConnectionString, "SELECT current_database()");

        Assert.Equal(FixtureDatabase.Name, currentDatabase);
    }

    // Proves the server the tests reach is PostgreSQL 18, the version compose.yaml pins.
    [Fact]
    public async Task Server_VersionNumber_IsPostgres18()
    {
        string versionText = await ScalarTextAsync(FixtureDatabase.ConnectionString, "SHOW server_version_num");
        int versionNumber = int.Parse(versionText, CultureInfo.InvariantCulture);

        Assert.Equal(18, versionNumber / 10000);
    }

    // Proves the fixture's connection string keeps the server's host, port, user, and password and changes only the
    // database. The passwords are compared into a local bool, so a failure cannot print either of them.
    [Fact]
    public void ConnectionString_ComparedWithServer_DiffersOnlyInDatabase()
    {
        NpgsqlConnectionStringBuilder server = new(ServerConnectionString());
        NpgsqlConnectionStringBuilder scratch = new(FixtureDatabase.ConnectionString);

        Assert.Equal(server.Host, scratch.Host);
        Assert.Equal(server.Port, scratch.Port);
        Assert.Equal(server.Username, scratch.Username);
        bool samePassword = string.Equals(server.Password, scratch.Password, StringComparison.Ordinal);
        Assert.True(samePassword);
        Assert.Equal(FixtureDatabase.Name, scratch.Database);
    }

    // Proves a database created here exists, and that after a connection to it was opened and closed, DisposeAsync still
    // drops it, so a connection left over from a test cannot keep a scratch database alive.
    [Fact]
    public async Task DisposeAsync_AfterConnectionOpenedAndClosed_DropsDatabase()
    {
        string server = ServerConnectionString();
        await using ScratchDatabase database = await ScratchDatabase.CreateAsync(server, TestContext.Current.CancellationToken);
        Assert.Equal(1L, await CountDatabasesNamedAsync(server, database.Name));

        await using (NpgsqlConnection connection = new(database.ConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await connection.CloseAsync();
        }

        await database.DisposeAsync();

        Assert.Equal(0L, await CountDatabasesNamedAsync(server, database.Name));
    }

    // Proves a second DisposeAsync on the same object throws nothing. The second call is made and checked in the test
    // body; the await using at the top only drops the database if an assertion fails first.
    [Fact]
    public async Task DisposeAsync_SecondCall_ThrowsNothing()
    {
        string server = ServerConnectionString();
        await using ScratchDatabase database = await ScratchDatabase.CreateAsync(server, TestContext.Current.CancellationToken);
        await database.DisposeAsync();

        Exception? second = await Record.ExceptionAsync(() => database.DisposeAsync().AsTask());

        Assert.Null(second);
    }

    // Proves DropAsync drops a database created here by its name, and that a later DisposeAsync on that object throws
    // nothing, because the drop of a database that no longer exists is not an error. The later call is made and checked
    // in the test body.
    [Fact]
    public async Task DropAsync_CreatedDatabase_DropsItAndLaterDisposeThrowsNothing()
    {
        string server = ServerConnectionString();
        await using ScratchDatabase database = await ScratchDatabase.CreateAsync(server, TestContext.Current.CancellationToken);

        await ScratchDatabase.DropAsync(server, database.Name, TestContext.Current.CancellationToken);

        Assert.Equal(0L, await CountDatabasesNamedAsync(server, database.Name));
        Exception? later = await Record.ExceptionAsync(() => database.DisposeAsync().AsTask());
        Assert.Null(later);
    }

    // Proves DropAsync with a name of the scratch shape that names no database throws nothing.
    [Fact]
    public async Task DropAsync_NameOfNoDatabase_ThrowsNothing()
    {
        Exception? exception = await Record.ExceptionAsync(
            () => ScratchDatabase.DropAsync(
                ServerConnectionString(),
                "p2p_test_ffffffffffffffffffffffffffffffff",
                TestContext.Current.CancellationToken));

        Assert.Null(exception);
    }

    // Proves a wrong password gives InvalidOperationException with the message for the settings' source, keeps the
    // server's refusal as the inner exception, and that neither the wrong nor the real password appears anywhere in the
    // exception's full text. If the call does not throw, the database it made is dropped at once and the type check
    // fails on null.
    [Fact]
    public async Task TestDatabaseFactoryCreateAsync_WrongPassword_ThrowsCannotConnectWithoutPasswords()
    {
        TestDatabaseSettings settings = TestDatabaseSettings.Read();
        string realPassword = new NpgsqlConnectionStringBuilder(settings.ConnectionString).Password ?? "";
        string wrongPassword = "wrong-" + Guid.NewGuid().ToString("N");
        NpgsqlConnectionStringBuilder wrongBuilder = new(settings.ConnectionString) { Password = wrongPassword };
        TestDatabaseSettings wrongSettings = new(wrongBuilder.ConnectionString, settings.Source);

        Exception? recorded = await Record.ExceptionAsync(async () =>
        {
            ScratchDatabase unexpected = await TestDatabaseFactory.CreateAsync(wrongSettings, TestContext.Current.CancellationToken);
            await unexpected.DisposeAsync();
        });

        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(recorded);
        Assert.Equal(TestDatabaseSettings.CannotConnectMessage(settings.Source), exception.Message);
        PostgresException refusal = Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
        Assert.Equal("28P01", refusal.SqlState);

        // A missing real password cannot leak, and Contains with an empty text would always be true.
        string fullText = exception.ToString();
        bool holdsWrongPassword = fullText.Contains(wrongPassword, StringComparison.Ordinal);
        bool holdsRealPassword = realPassword.Length > 0 && fullText.Contains(realPassword, StringComparison.Ordinal);
        Assert.False(holdsWrongPassword);
        Assert.False(holdsRealPassword);
    }

    // Proves ToString of the fixture's database is its name, so printing the object cannot show its connection string.
    // The comparison is stored in a local bool: if ToString ever returned more than the name, a failed Assert.Equal
    // would print that text, and it could hold the connection string.
    [Fact]
    public void ToString_FixtureDatabase_ReturnsName()
    {
        bool returnsName = string.Equals(FixtureDatabase.Name, FixtureDatabase.ToString(), StringComparison.Ordinal);

        Assert.True(returnsName);
    }

    // The server connection string, read the way the fixture reads it.
    private static string ServerConnectionString()
    {
        return TestDatabaseSettings.Read().ConnectionString;
    }

    // Returns how many rows of the server's catalog of databases have the given name: 1 when the database exists, 0 when
    // it is gone. The name is passed as a parameter.
    private static async Task<long> CountDatabasesNamedAsync(string serverConnectionString, string name)
    {
        await using NpgsqlConnection connection = new(serverConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = new("SELECT count(*) FROM pg_database WHERE datname = @name", connection);
        command.Parameters.AddWithValue("name", name);
        object? scalar = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return Convert.ToInt64(scalar, CultureInfo.InvariantCulture);
    }

    // Runs a query that returns one value and returns that value as text.
    private static async Task<string> ScalarTextAsync(string connectionString, string sql)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = new(sql, connection);
        object? scalar = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return Convert.ToString(scalar, CultureInfo.InvariantCulture) ?? "";
    }
}
