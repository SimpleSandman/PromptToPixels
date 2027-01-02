using PromptToPixels.Api.Security;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests AuthenticationSettings.Read on configurations built in memory: a missing, empty, or blank value is refused with a
/// fixed message for each setting, and two set values come back unchanged.
/// </summary>
/// <remarks>
/// Interview angle: security settings have no default. An API that started without an authority or an audience would accept
/// nobody or the wrong callers, and the first sign would be a failed request. This one stops at start and names the setting
/// to fix. The messages are compared with literals, so a change to their wording is a visible decision.
/// </remarks>
public class AuthenticationSettingsTests
{
    // The message for a missing authority, written out.
    private const string ExpectedAuthorityMessage =
        "The setting Authentication:Authority is not set. Set it as a user secret or as the environment variable"
        + " Authentication__Authority.";

    // The message for a missing audience, written out.
    private const string ExpectedAudienceMessage =
        "The setting Authentication:Audience is not set. Set it as a user secret or as the environment variable"
        + " Authentication__Audience.";

    // Two values that Read has to return as they are. The space at the end of the second would be lost by a trim.
    private const string AuthorityValue = "https://authority.test/path/";
    private const string AudienceValue = "audience-from-configuration ";

    // Proves a missing (null here), an empty, and a blank authority are refused with the authority's message, while the
    // audience is set.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Read_AuthorityMissingEmptyOrBlank_ThrowsFixedMessage(string? authority)
    {
        IConfiguration configuration = Configuration(authority, AudienceValue);

        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => AuthenticationSettings.Read(configuration));

        Assert.Equal(ExpectedAuthorityMessage, exception.Message);
    }

    // Proves the same for the audience, while the authority is set.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Read_AudienceMissingEmptyOrBlank_ThrowsFixedMessage(string? audience)
    {
        IConfiguration configuration = Configuration(AuthorityValue, audience);

        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => AuthenticationSettings.Read(configuration));

        Assert.Equal(ExpectedAudienceMessage, exception.Message);
    }

    // Proves two set values come back unchanged, each in its own property, so the refusals above are about the values.
    [Fact]
    public void Read_BothSet_ReturnsValuesUnchanged()
    {
        AuthenticationSettings settings = AuthenticationSettings.Read(Configuration(AuthorityValue, AudienceValue));

        Assert.Equal(AuthorityValue, settings.Authority);
        Assert.Equal(AudienceValue, settings.Audience);
    }

    // A configuration with the two keys, written out. A null value leaves its key out.
    private static IConfiguration Configuration(string? authority, string? audience)
    {
        Dictionary<string, string?> values = [];
        if (authority is not null)
        {
            values["Authentication:Authority"] = authority;
        }

        if (audience is not null)
        {
            values["Authentication:Audience"] = audience;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
