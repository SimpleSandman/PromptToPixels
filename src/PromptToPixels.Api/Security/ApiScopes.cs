namespace PromptToPixels.Api.Security;

/// <summary>The scopes of the API, and the type of the claim that carries them in a token.</summary>
/// <remarks>
/// The name of a scope is also the name of the authorization policy that asks for it, so a route names the scope it needs
/// and there is no second list of names to keep in step.
/// </remarks>
public static class ApiScopes
{
    /// <summary>The scope, and the policy, of the routes that read a job.</summary>
    public const string JobsRead = "jobs.read";

    /// <summary>The scope, and the policy, of the route that creates a job.</summary>
    public const string JobsWrite = "jobs.write";

    /// <summary>The type of the claims that hold scopes. No other claim type counts.</summary>
    public const string ClaimType = "scope";
}
