using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Starts the API inside the test process on a connection string the test chooses, in an environment the test chooses,
/// with an optional change to its services.
/// </summary>
/// <remarks>
/// <para>
/// The connection string is added in <see cref="CreateHost"/> with <c>ConfigureHostConfiguration</c>, and the values
/// added there reach the entry point through its arguments. Arguments rank above environment variables and user secrets,
/// so the test's value wins over the developer's own connection string. <c>ApiFixture</c> checks that it did before it
/// hands the host out.
/// </para>
/// <para>
/// The factory keeps the connection string, which holds a password. It does not override <see cref="object.ToString"/>,
/// so nothing prints the value, and no test passes the factory to an assert.
/// </para>
/// </remarks>
public sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    /// <summary>The configuration key the API reads its connection string from.</summary>
    public const string ConnectionStringKey = "ConnectionStrings:PromptToPixels";

    // The scratch database's connection string. It holds a password.
    private readonly string _connectionString;

    // Development or Production, as the test asks.
    private readonly string _environmentName;

    // Runs after the API's own registrations, or null for none.
    private readonly Action<IServiceCollection>? _configureServices;

    /// <summary>Keeps the three values for the host this factory starts.</summary>
    /// <param name="connectionString">The connection string of the scratch database. Never the development database.</param>
    /// <param name="environmentName">The environment name of the host.</param>
    /// <param name="configureServices">
    /// A change to the API's services, run after the API's own registrations, or null for none.
    /// </param>
    public ApiTestFactory(string connectionString, string environmentName, Action<IServiceCollection>? configureServices = null)
    {
        _connectionString = connectionString;
        _environmentName = environmentName;
        _configureServices = configureServices;
    }

    /// <summary>Adds the connection string as host configuration, then builds the host as the base class does.</summary>
    /// <param name="builder">The host builder.</param>
    /// <returns>The host the base class builds.</returns>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { [ConnectionStringKey] = _connectionString }));
        return base.CreateHost(builder);
    }

    /// <summary>Sets the environment name, and passes the change to the services on.</summary>
    /// <param name="builder">The web host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        if (_configureServices is not null)
        {
            builder.ConfigureTestServices(_configureServices);
        }
    }
}
