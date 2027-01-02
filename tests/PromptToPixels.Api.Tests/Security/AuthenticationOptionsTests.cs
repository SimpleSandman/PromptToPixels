using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

using PromptToPixels.Api.Tests.Hosting;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests the options of the bearer scheme as a running host builds them: the authority and the audience from the settings,
/// and plain HTTP for the metadata document in Development only.
/// </summary>
/// <remarks>
/// Interview angle: a switch that loosens security for a developer needs a test that it is closed in Production. No request
/// in these tests fetches a metadata document, so nothing else would notice the option in the wrong environment. The
/// options are read from the host's own services, after every registration has run.
/// </remarks>
public class AuthenticationOptionsTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    // Proves the authority of the scheme is the one the test host set.
    [Fact]
    public void BearerOptions_Authority_EqualsTheSetting()
    {
        Assert.Equal("https://issuer.test", BearerOptions(Environments.Development).Authority);
    }

    // Proves the audience of the scheme is the one the test host set.
    [Fact]
    public void BearerOptions_Audience_EqualsTheSetting()
    {
        Assert.Equal("p2p-api-tests", BearerOptions(Environments.Development).Audience);
    }

    // Proves the metadata document may come over plain HTTP in Development and has to come over HTTPS in Production.
    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public void BearerOptions_RequireHttpsMetadata_IsOffInDevelopmentOnly(string environmentName, bool expected)
    {
        Assert.Equal(expected, BearerOptions(environmentName).RequireHttpsMetadata);
    }

    // The options of the scheme Bearer, from the services of the environment's host.
    private JwtBearerOptions BearerOptions(string environmentName)
    {
        return fixture
            .Host(environmentName)
            .Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
    }
}
