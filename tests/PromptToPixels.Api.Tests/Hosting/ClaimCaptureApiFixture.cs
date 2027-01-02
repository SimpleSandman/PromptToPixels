using System.Security.Claims;

using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>Keeps the claims of the last token that a host accepted.</summary>
public sealed class CapturedClaims
{
    /// <summary>The claims, in the order of the principal. Empty until a token was accepted.</summary>
    public IReadOnlyList<Claim> Claims { get; private set; } = [];

    /// <summary>Replaces the claims with those of a principal.</summary>
    /// <param name="principal">The principal of a validated token, or null for none.</param>
    public void Keep(ClaimsPrincipal? principal)
    {
        Claims = principal?.Claims.ToArray() ?? [];
    }
}

/// <summary>An <see cref="ApiFixture"/> whose hosts keep the claims of every token they accept, for a test to read.</summary>
/// <remarks>
/// The bearer handler raises an event after it has validated a token, and this fixture only reads in it: it changes no
/// claim and no result. So a test sees the claims exactly as the API's own authorization gets them. The tests of one class
/// run one after another, so a test reads the claims of its own request.
/// </remarks>
public sealed class ClaimCaptureApiFixture : ApiFixture
{
    /// <summary>A fixture with nothing captured yet.</summary>
    public ClaimCaptureApiFixture()
        : this(new CapturedClaims())
    {
    }

    // Adds the reading event to every host of this fixture.
    private ClaimCaptureApiFixture(CapturedClaims captured)
        : base(
            services => services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                options => options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        captured.Keep(context.Principal);
                        return Task.CompletedTask;
                    },
                }),
            useKestrel: false)
    {
        Captured = captured;
    }

    /// <summary>The claims of the last token that a host of this fixture accepted.</summary>
    public CapturedClaims Captured { get; }
}
