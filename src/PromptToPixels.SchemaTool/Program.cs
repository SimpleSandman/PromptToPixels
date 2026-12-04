using Microsoft.Extensions.Configuration;

using PromptToPixels.Data.Schema;

// The console reads the configuration, the clock, and its own folder, and nothing else. Every rule of the two commands
// is in SchemaToolCommand in PromptToPixels.Data, where the tests drive it against scratch databases.

// 1. The connection string from the environment variable ConnectionStrings__PromptToPixels. Each source is read on a
// root of its own, so that each value is known to come from its own source.
IConfigurationRoot environment = new ConfigurationBuilder().AddEnvironmentVariables().Build();
string? fromEnvironmentVariable = environment[SchemaToolCommand.ConfigurationKey];

// 2. The connection string from the user's secrets file that UserSecretsId in the project file names. It is added with
// optional: true, because a machine may have no secrets file.
IConfigurationRoot secrets = new ConfigurationBuilder().AddUserSecrets<Program>(optional: true).Build();
string? fromUserSecrets = secrets[SchemaToolCommand.ConfigurationKey];

// 3. The environment variable wins over the user secret, which is how another machine supplies its own.
string? connectionString = SchemaToolCommand.ChooseConnectionString(fromEnvironmentVariable, fromUserSecrets);

// 4. The command runs with the current time in UTC and the program's own folder, AppContext.BaseDirectory, and writes
// to the console. The scaffold command searches for the repository root from that folder upward, so the folder the
// program is started from does not decide where the generated files go. Its result is returned from here as the exit
// code: 0, 1, or 2.
return await SchemaToolCommand.RunAsync(
    args,
    connectionString,
    TimeProvider.System.GetUtcNow(),
    AppContext.BaseDirectory,
    Console.Out,
    CancellationToken.None);
