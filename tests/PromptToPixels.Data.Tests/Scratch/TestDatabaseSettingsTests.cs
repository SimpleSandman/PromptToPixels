using PromptToPixels.Data.TestSupport;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests TestDatabaseSettings without reading any real source: how Choose picks between the two values, the message
/// when neither is set, the two constants, ToString, and the message for a failed connection.
/// </summary>
/// <remarks>
/// Interview angle: configuration logic made testable by keeping the choice pure. Read only fetches two values, and
/// Choose decides, so every rule of the choice is tested with plain words instead of real secrets. The messages are
/// compared whole, as literals, because they are what a developer sees when the database is missing, and each one must
/// name the fix without ever showing a connection string.
/// </remarks>
public class TestDatabaseSettingsTests
{
    // The message when neither source holds a value, written out as a literal.
    private const string NotConfiguredText =
        "No connection string for the test database was found. Start Postgres from the repository root with the"
        + " command docker compose up -d --wait, then set the user secret ConnectionStrings:PromptToPixels as the"
        + " README of PromptToPixels.Data.Tests describes. Where no user secret exists, set the environment variable"
        + " ConnectionStrings__PromptToPixels.";

    // The message for a failed connection whose string came from the environment variable, written out as a literal.
    private const string CannotConnectFromEnvironmentText =
        "Could not connect to the test database with the connection string from the environment variable"
        + " ConnectionStrings__PromptToPixels. Check that Postgres is running (docker compose up -d --wait from the"
        + " repository root) and that the password in that connection string equals POSTGRES_PASSWORD in the .env file.";

    // The message for a failed connection whose string came from the user secret, written out as a literal.
    private const string CannotConnectFromSecretsText =
        "Could not connect to the test database with the connection string from the user secret"
        + " ConnectionStrings:PromptToPixels. Check that Postgres is running (docker compose up -d --wait from the"
        + " repository root) and that the password in that connection string equals POSTGRES_PASSWORD in the .env file.";

    // Proves a value from the environment alone is used as given, with the source EnvironmentVariable.
    [Fact]
    public void Choose_OnlyEnvironmentValue_UsesEnvironmentVariable()
    {
        TestDatabaseSettings settings = TestDatabaseSettings.Choose("value-from-environment", null);

        Assert.Equal("value-from-environment", settings.ConnectionString);
        Assert.Equal(TestDatabaseSource.EnvironmentVariable, settings.Source);
    }

    // Proves the environment value wins when both sources hold one, which is how a run on another machine supplies its
    // own connection string.
    [Fact]
    public void Choose_BothValues_EnvironmentVariableWins()
    {
        TestDatabaseSettings settings = TestDatabaseSettings.Choose("value-from-environment", "value-from-secrets");

        Assert.Equal("value-from-environment", settings.ConnectionString);
        Assert.Equal(TestDatabaseSource.EnvironmentVariable, settings.Source);
    }

    // Proves an environment value that is null, empty, or only white space counts as missing, so the user secret is used,
    // with the source UserSecrets.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Choose_MissingEnvironmentValue_UsesUserSecrets(string? fromEnvironmentVariable)
    {
        TestDatabaseSettings settings = TestDatabaseSettings.Choose(fromEnvironmentVariable, "value-from-secrets");

        Assert.Equal("value-from-secrets", settings.ConnectionString);
        Assert.Equal(TestDatabaseSource.UserSecrets, settings.Source);
    }

    // Proves that when both values are missing, in any mix of null, empty, and blank, Choose throws
    // InvalidOperationException with the whole message that names the fix.
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData(" ", null)]
    [InlineData(null, " ")]
    public void Choose_BothMissing_ThrowsNotConfigured(string? fromEnvironmentVariable, string? fromUserSecrets)
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => TestDatabaseSettings.Choose(fromEnvironmentVariable, fromUserSecrets));

        Assert.Equal(NotConfiguredText, exception.Message);
    }

    // Proves ToString names the type and the source and nothing else, so printing the settings cannot show the
    // connection string.
    [Fact]
    public void ToString_Settings_NamesOnlyTheSource()
    {
        TestDatabaseSettings settings = new("value-from-secrets", TestDatabaseSource.UserSecrets);

        Assert.Equal("TestDatabaseSettings (source: UserSecrets)", settings.ToString());
    }

    // Proves the configuration key and the environment variable name are the literal texts the README and the hand
    // steps use.
    [Theory]
    [InlineData("ConnectionStrings:PromptToPixels", TestDatabaseSettings.ConfigurationKey)]
    [InlineData("ConnectionStrings__PromptToPixels", TestDatabaseSettings.EnvironmentVariableName)]
    public void Constant_Value_IsLiteral(string expected, string actual)
    {
        Assert.Equal(expected, actual);
    }

    // Proves the message for a failed connection names the source it was given and the two likely causes, as whole
    // literal texts.
    [Theory]
    [InlineData(TestDatabaseSource.EnvironmentVariable, CannotConnectFromEnvironmentText)]
    [InlineData(TestDatabaseSource.UserSecrets, CannotConnectFromSecretsText)]
    public void CannotConnectMessage_EachSource_IsLiteral(TestDatabaseSource source, string expected)
    {
        Assert.Equal(expected, TestDatabaseSettings.CannotConnectMessage(source));
    }

    // Proves a source value outside the enum is refused with ArgumentOutOfRangeException naming the parameter, instead
    // of a message that names the wrong place to fix.
    [Fact]
    public void CannotConnectMessage_UndefinedSource_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            "source",
            () => TestDatabaseSettings.CannotConnectMessage((TestDatabaseSource)99));
    }
}
