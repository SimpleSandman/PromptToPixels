using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace PromptToPixels.Api.Security;

/// <summary>Registers the token validation and the authorization policies of the API.</summary>
/// <remarks>
/// <para>
/// This is the one place that says which tokens the API accepts and what a token has to hold. The bearer options get four
/// values and no more. The issuer name and the signing keys come from the metadata document of the identity provider, and
/// the checks of the lifetime, the audience, and the signature are the framework's defaults, so there is no check here that
/// could be switched off by mistake.
/// </para>
/// <para>
/// The fallback policy closes everything that names no policy of its own. So a route that a later change adds without one
/// asks for a valid token instead of being open.
/// </para>
/// </remarks>
public static class SecurityRegistration
{
    /// <summary>
    /// Registers JWT bearer as the default scheme, one policy for each scope, the fallback policy, and the scope handler.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The authority and the audience, read at start.</param>
    /// <returns><paramref name="services"/>, so that calls can be chained.</returns>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services, AuthenticationSettings settings)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = settings.Authority;
                options.Audience = settings.Audience;

                // Claims keep the names they have in the token, so the scope check and a later reader of sub see those.
                options.MapInboundClaims = false;
            });

        // The fourth value. In Development the metadata document may come over plain HTTP, for a provider on the
        // developer's own machine. Everywhere else the option keeps its default of true. The environment is read from the
        // services when the options are built, not while the services are registered.
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IHostEnvironment>((options, environment) =>
            {
                if (environment.IsDevelopment())
                {
                    options.RequireHttpsMetadata = false;
                }
            });

        // A policy is named after its scope. The fallback policy applies where no endpoint names a policy.
        services
            .AddAuthorizationBuilder()
            .AddPolicy(ApiScopes.JobsRead, policy => policy.Requirements.Add(new ScopeRequirement(ApiScopes.JobsRead)))
            .AddPolicy(ApiScopes.JobsWrite, policy => policy.Requirements.Add(new ScopeRequirement(ApiScopes.JobsWrite)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddSingleton<IAuthorizationHandler, ScopeAuthorizationHandler>();

        return services;
    }
}
