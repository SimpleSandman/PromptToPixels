using Xunit;

namespace PromptToPixels.Api.Tests;

/// <summary>
/// Tests DatabaseSettings.ReadConnectionString on configurations built in memory: a missing, empty, or blank value is
/// refused with one fixed message, and a value comes back unchanged.
/// </summary>
/// <remarks>
/// Interview angle: failing fast with a message that names the fix, and never the secret. The message is compared with
/// a literal, so a change to its wording is a visible decision. The value is a plain word, not a connection string, and
/// it is compared in a local bool, so no assert receives it.
/// </remarks>
public class DatabaseSettingsTests
{
    // The message the API gives when no connection string is set, written out.
    private const string ExpectedMessage =
        "The connection string ConnectionStrings:PromptToPixels is not set. Set it as a user secret or as the environment"
        + " variable ConnectionStrings__PromptToPixels.";

    // Proves a configuration without the key is refused with InvalidOperationException and the fixed message, which
    // names the key and holds no value.
    [Fact]
    public void ReadConnectionString_KeyMissing_ThrowsWithFixedMessage()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();

        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => DatabaseSettings.ReadConnectionString(configuration));

        Assert.Equal(ExpectedMessage, exception.Message);
    }

    // Proves an empty value and a value of spaces only are refused the same way.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReadConnectionString_BlankValue_ThrowsWithFixedMessage(string value)
    {
        IConfiguration configuration = WithConnectionString(value);

        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => DatabaseSettings.ReadConnectionString(configuration));

        Assert.Equal(ExpectedMessage, exception.Message);
    }

    // Proves a set value comes back unchanged. The compare goes into a local bool, so no assert receives the text.
    [Fact]
    public void ReadConnectionString_ValueSet_ReturnsItUnchanged()
    {
        const string value = "value-from-configuration";
        IConfiguration configuration = WithConnectionString(value);

        bool unchanged = string.Equals(value, DatabaseSettings.ReadConnectionString(configuration), StringComparison.Ordinal);

        Assert.True(unchanged, "The connection string did not come back unchanged.");
    }

    // A configuration that holds only the connection string key, with the given value.
    private static IConfiguration WithConnectionString(string value)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PromptToPixels"] = value })
            .Build();
    }
}
