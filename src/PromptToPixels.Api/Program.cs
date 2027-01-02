using System.Text.Json.Serialization;

using PromptToPixels.Api;
using PromptToPixels.Api.Jobs;
using PromptToPixels.Api.Security;
using PromptToPixels.Api.Seeds;
using PromptToPixels.Data;

// The entry point of the HTTP API. The order below is fixed: the configuration is read before any service is
// registered, the error handling comes before the token check, and the token check comes before the routes.

// Command-line arguments rank above environment variables, which rank above the user secrets (loaded in Development),
// which rank above the appsettings files. The tests pass their connection string and their two authentication settings
// through the arguments.
var builder = WebApplication.CreateBuilder(args);

// Read once. A host without a connection string stops here with a message that names the fix.
string connectionString = DatabaseSettings.ReadConnectionString(builder.Configuration);

// Read once as well: who issues the tokens, and the audience they have to name. A host without one of the two stops
// here.
AuthenticationSettings authenticationSettings = AuthenticationSettings.Read(builder.Configuration);

// The largest request body, for all requests. The server's default is 30,000,000 bytes, far more than a job request
// needs.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = ApiLimits.MaxRequestBodyBytes);

// The context factory, the clock, and the job repository.
builder.Services.AddJobStore(connectionString);

// A random seed for a request that names none.
builder.Services.AddSingleton<ISeedSource, RandomSeedSource>();

// The bearer scheme, one policy for each scope, and the fallback policy that asks for a valid token everywhere else.
builder.Services.AddApiSecurity(authenticationSettings);

// Problem details bodies for errors: the exception handler and the status code pages below write them.
builder.Services.AddProblemDetails();

// By default a failed binding throws in Development and gives a bare 400 elsewhere. False everywhere, so both
// environments answer the same way, and the status code pages give that 400 its problem details body.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

// A request body with a member the type does not have, or with a member given twice, is refused instead of having a
// part of it ignored.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.SerializerOptions.AllowDuplicateProperties = false;
});

WebApplication app = builder.Build();

// Catches and logs an unhandled exception, and writes a problem details 500.
app.UseExceptionHandler();

// Gives a problem details body to an error response that has no body yet, such as a 404, a failed binding's 400, or the
// 401 and the 403 of the two calls below. It has to stand before them to see their answers.
app.UseStatusCodePages();

// Validates the token of the request, then checks the policy of the route. A request that fails either one ends here,
// before its handler runs.
app.UseAuthentication();
app.UseAuthorization();

app.MapJobEndpoints();

app.Run();
