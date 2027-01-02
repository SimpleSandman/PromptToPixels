using System.Net.Http.Headers;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using PromptToPixels.Api.Tests.Security;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Starts the API inside the test process on a connection string the test chooses, in an environment the test chooses,
/// with an optional change to its services, and puts a valid token on every client.
/// </summary>
/// <remarks>
/// <para>
/// The connection string is added in <see cref="CreateHost"/> with <c>ConfigureHostConfiguration</c>, and the values
/// added there reach the entry point through its arguments. Arguments rank above environment variables and user secrets,
/// so the test's value wins over the developer's own connection string. <c>ApiFixture</c> checks that it did before it
/// hands the host out. The two authentication settings take the same way.
/// </para>
/// <para>
/// The API validates the token of every request here as it does outside a test. One thing is changed: the issuer name and
/// the signing keys come from <see cref="TestTokens.Document"/>, a metadata document made in memory, and not from an
/// identity provider. No validation rule is changed, so a test that expects a refusal gets it from the API's own setup.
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

    /// <summary>The configuration key the API reads the authority from.</summary>
    public const string AuthorityKey = "Authentication:Authority";

    /// <summary>The configuration key the API reads the audience from.</summary>
    public const string AudienceKey = "Authentication:Audience";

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

    /// <summary>
    /// Adds the connection string and the two authentication settings as host configuration, then builds the host as the
    /// base class does.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <returns>The host the base class builds.</returns>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [ConnectionStringKey] = _connectionString,
                [AuthorityKey] = TestTokens.Authority,
                [AudienceKey] = TestTokens.Audience,
            }));
        return base.CreateHost(builder);
    }

    /// <summary>
    /// Sets the environment name, gives the bearer handler the test's metadata document, and passes the change to the
    /// services on.
    /// </summary>
    /// <param name="builder">The web host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);

        // Configure and not PostConfigure: the handler's own post-configuration decides whether it uses a document it was
        // given or requests one, and every Configure action runs before it.
        builder.ConfigureTestServices(services => services.Configure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme,
            options => options.Configuration = TestTokens.Document));

        if (_configureServices is not null)
        {
            builder.ConfigureTestServices(_configureServices);
        }
    }

    /// <summary>
    /// Puts the default token on a client, after the base class has set the client up. So a test that is not about tokens
    /// names none, and a test that is about them replaces the header or sets it to null.
    /// </summary>
    /// <param name="client">The client that a test asked for, on the in-memory server or on Kestrel.</param>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(JwtBearerDefaults.AuthenticationScheme, TestTokens.Default);
    }
}
