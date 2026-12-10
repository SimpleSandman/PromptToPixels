using System.Net;

using Microsoft.EntityFrameworkCore;

using PromptToPixels.Data.Scratch;
using PromptToPixels.Data.TestSupport;

using Xunit;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Gives a test class one scratch database with the schema, and one API host for each environment name the class asks
/// for, all on that database.
/// </summary>
/// <remarks>
/// <para>
/// Before a host is handed out, the fixture asks the host's own context factory for a context and reads the database
/// name of its connection without opening it, and <see cref="DatabaseNameGuard.Ensure"/> compares it with the scratch
/// database's name. So a host that would read the developer's own database never gets a request. Every host comes from
/// <see cref="ApiTestFactory"/>, so every host gets the scratch connection string.
/// </para>
/// <para>
/// A class names this type in <c>IClassFixture</c>. A class that needs a change to the API's services or a host on
/// Kestrel names a derived fixture, because xUnit makes a class fixture with its parameterless constructor.
/// Disposing disposes the hosts first and then drops the database.
/// </para>
/// </remarks>
public class ApiFixture : IAsyncLifetime
{
    // A change to the API's services for every host of this fixture, or null for none.
    private readonly Action<IServiceCollection>? _configureServices;

    // True when every host of this fixture runs on Kestrel at the loopback address.
    private readonly bool _useKestrel;

    // The hosts handed out so far, by environment name.
    private readonly Dictionary<string, ApiTestFactory> _hosts = new(StringComparer.Ordinal);

    // Guards the dictionary, so a host is made once per environment name.
    private readonly Lock _hostsLock = new();

    // Null until InitializeAsync has created it.
    private ScratchDatabase? _database;

    /// <summary>A fixture whose hosts run in memory with the API's own services.</summary>
    public ApiFixture()
        : this(configureServices: null, useKestrel: false)
    {
    }

    /// <summary>A fixture whose hosts get the given change to their services, in memory or on Kestrel.</summary>
    /// <param name="configureServices">A change run after the API's own registrations, or null for none.</param>
    /// <param name="useKestrel">True to run every host on Kestrel at the loopback address, on a port the system picks.</param>
    protected ApiFixture(Action<IServiceCollection>? configureServices, bool useKestrel)
    {
        _configureServices = configureServices;
        _useKestrel = useKestrel;
    }

    /// <summary>The name of the class's scratch database. Not a secret.</summary>
    public string DatabaseName => Database.Name;

    // The scratch database. InitializeAsync creates it before the first test, and when that fails every test fails first.
    private ScratchDatabase Database =>
        _database ?? throw new InvalidOperationException("The fixture's scratch database was not created.");

    /// <summary>Reads the database name of a host's connection, through the host's own context factory.</summary>
    /// <param name="host">A started host.</param>
    /// <returns>The database name the connection reports, without opening it.</returns>
    public static string? HostDatabaseName(ApiTestFactory host)
    {
        IDbContextFactory<PromptToPixelsDbContext> factory =
            host.Services.GetRequiredService<IDbContextFactory<PromptToPixelsDbContext>>();
        using PromptToPixelsDbContext context = factory.CreateDbContext();
        return context.Database.GetDbConnection().Database;
    }

    /// <summary>Creates the scratch database with the schema.</summary>
    /// <returns>A task that completes when the database exists and the scripts are applied.</returns>
    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabaseFactory.CreateWithSchemaAsync(
            TestDatabaseSettings.Read(),
            TestContext.Current.CancellationToken);
    }

    /// <summary>Returns the host for an environment name, started and checked, made on the first request.</summary>
    /// <param name="environmentName">Development or Production.</param>
    /// <returns>A host that uses the class's scratch database.</returns>
    /// <exception cref="InvalidOperationException">The host would use another database. It is disposed first.</exception>
    public ApiTestFactory Host(string environmentName)
    {
        lock (_hostsLock)
        {
            if (_hosts.TryGetValue(environmentName, out ApiTestFactory? existing))
            {
                return existing;
            }

            ApiTestFactory host = new(Database.ConnectionString, environmentName, _configureServices);
            try
            {
                if (_useKestrel)
                {
                    // Called before the factory is initialized. Port 0 lets the system pick a free port.
                    host.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
                    host.StartServer();
                }

                DatabaseNameGuard.Ensure(HostDatabaseName(host), Database.Name);
            }
            catch
            {
                host.Dispose();
                throw;
            }

            _hosts.Add(environmentName, host);
            return host;
        }
    }

    /// <summary>Counts the job rows of the scratch database, through the host's own context factory.</summary>
    /// <param name="environmentName">The environment name of the host to read through.</param>
    /// <returns>The number of rows in <c>jobs</c>.</returns>
    public async Task<int> CountJobsAsync(string environmentName)
    {
        IDbContextFactory<PromptToPixelsDbContext> factory =
            Host(environmentName).Services.GetRequiredService<IDbContextFactory<PromptToPixelsDbContext>>();
        await using PromptToPixelsDbContext context =
            await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        return await context.Jobs.CountAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Disposes every host, then drops the scratch database.</summary>
    /// <returns>A task that completes when the hosts are stopped and the database is dropped.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (ApiTestFactory host in _hosts.Values)
        {
            await host.DisposeAsync();
        }

        _hosts.Clear();

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }
}
