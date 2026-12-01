using Microsoft.Extensions.Configuration;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// The connection string for the test database, and where it came from.
/// </summary>
/// <remarks>
/// <para>
/// The connection string comes from one of two sources, read separately so that the code knows which one gave it. An
/// environment variable wins, which is how a run on another machine supplies its own. Otherwise the user secret is used,
/// which is where a developer keeps it on this machine. The user secret holds the same password as the <c>.env</c> file
/// that Docker Compose reads, because each tool reads the source its own documentation describes.
/// </para>
/// <para>
/// With neither source set, <see cref="Choose"/> throws with a message that names the fix. The database tests then fail
/// instead of being skipped, so a missing database cannot pass unnoticed.
/// </para>
/// <para>
/// It is a class and not a record, so that nothing prints its members by itself. <see cref="ToString"/> names the source
/// only, and no member writes the connection string to a message.
/// </para>
/// </remarks>
public sealed class TestDatabaseSettings
{
    /// <summary>The configuration key that holds the connection string.</summary>
    public const string ConfigurationKey = "ConnectionStrings:PromptToPixels";

    /// <summary>
    /// The environment variable that holds the connection string. The double underscore stands for the colon of
    /// <see cref="ConfigurationKey"/>.
    /// </summary>
    public const string EnvironmentVariableName = "ConnectionStrings__PromptToPixels";

    /// <summary>The message of the exception <see cref="Choose"/> throws when neither source holds a value.</summary>
    public const string NotConfiguredMessage =
        "No connection string for the test database was found. Start Postgres from the repository root with the"
        + " command docker compose up -d --wait, then set the user secret " + ConfigurationKey + " as the README of"
        + " PromptToPixels.Data.Tests describes. Where no user secret exists, set the environment variable "
        + EnvironmentVariableName + ".";

    /// <summary>Stores both values as given, unchecked.</summary>
    /// <param name="connectionString">The connection string for the test database server.</param>
    /// <param name="source">Where the connection string came from.</param>
    public TestDatabaseSettings(string connectionString, TestDatabaseSource source)
    {
        ConnectionString = connectionString;
        Source = source;
    }

    /// <summary>The connection string for the test database server. It holds the password.</summary>
    public string ConnectionString { get; }

    /// <summary>Where <see cref="ConnectionString"/> came from.</summary>
    public TestDatabaseSource Source { get; }

    /// <summary>Picks the connection string from the two sources. It reads nothing itself.</summary>
    /// <param name="fromEnvironmentVariable">The value of the environment variable, or null when it is not set.</param>
    /// <param name="fromUserSecrets">The value of the user secret, or null when it is not set.</param>
    /// <returns>
    /// The environment value, as given and not trimmed, with the source <see cref="TestDatabaseSource.EnvironmentVariable"/>,
    /// when it is not null, empty, or only white space. Otherwise the user secret value, with the source
    /// <see cref="TestDatabaseSource.UserSecrets"/>, under the same condition.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Both values are null, empty, or only white space. The message is <see cref="NotConfiguredMessage"/>.
    /// </exception>
    public static TestDatabaseSettings Choose(string? fromEnvironmentVariable, string? fromUserSecrets)
    {
        if (!string.IsNullOrWhiteSpace(fromEnvironmentVariable))
        {
            return new TestDatabaseSettings(fromEnvironmentVariable, TestDatabaseSource.EnvironmentVariable);
        }

        if (!string.IsNullOrWhiteSpace(fromUserSecrets))
        {
            return new TestDatabaseSettings(fromUserSecrets, TestDatabaseSource.UserSecrets);
        }

        throw new InvalidOperationException(NotConfiguredMessage);
    }

    /// <summary>
    /// Reads <see cref="ConfigurationKey"/> from the environment variables and from the user secrets, and returns
    /// <see cref="Choose"/> of the two values.
    /// </summary>
    /// <returns>The chosen settings.</returns>
    /// <exception cref="InvalidOperationException">Neither source holds a value.</exception>
    public static TestDatabaseSettings Read()
    {
        // Two separate roots, so that each value is known to come from its own source. One root with both sources would
        // give only the winning value.
        IConfigurationRoot environment = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        IConfigurationRoot secrets = new ConfigurationBuilder().AddUserSecrets<TestDatabaseSettings>(optional: true).Build();
        return Choose(environment[ConfigurationKey], secrets[ConfigurationKey]);
    }

    /// <summary>
    /// Returns the message for a connection string that did not lead to the server, naming its source and the two
    /// likely causes.
    /// </summary>
    /// <param name="source">Where the connection string came from.</param>
    /// <returns>The message. It holds no connection string and no password.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a defined value.</exception>
    public static string CannotConnectMessage(TestDatabaseSource source)
    {
        string sourceText = source switch
        {
            TestDatabaseSource.EnvironmentVariable => "the environment variable " + EnvironmentVariableName,
            TestDatabaseSource.UserSecrets => "the user secret " + ConfigurationKey,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown test database source."),
        };

        return "Could not connect to the test database with the connection string from " + sourceText
            + ". Check that Postgres is running (docker compose up -d --wait from the repository root) and that the"
            + " password in that connection string equals POSTGRES_PASSWORD in the .env file.";
    }

    /// <summary>Names the type and the source, and never the connection string.</summary>
    /// <returns><c>TestDatabaseSettings (source: </c>, the name of the source, and <c>)</c>.</returns>
    public override string ToString()
    {
        return "TestDatabaseSettings (source: " + Source + ")";
    }
}
