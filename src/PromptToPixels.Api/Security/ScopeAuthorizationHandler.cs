using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

namespace PromptToPixels.Api.Security;

/// <summary>Meets a <see cref="ScopeRequirement"/> when a scope claim of the caller holds its scope.</summary>
/// <remarks>
/// The rule itself is in <see cref="ScopeSet"/>: this class only picks the claims. It never calls <c>Fail</c>: without the
/// scope the requirement stays unmet, and that is enough for a 403. It keeps no state, so one instance serves every
/// request.
/// </remarks>
public sealed class ScopeAuthorizationHandler : AuthorizationHandler<ScopeRequirement>
{
    /// <summary>Calls <c>Succeed</c> when the caller holds the scope, and does nothing otherwise.</summary>
    /// <param name="context">The authorization context, with the caller's claims.</param>
    /// <param name="requirement">The requirement to check.</param>
    /// <returns>A completed task: the check waits for nothing.</returns>
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
    {
        // The claim type is compared here and not by a lookup method of the principal, so the code shows that the compare
        // is ordinal.
        IEnumerable<string> claimValues = context.User.Claims
            .Where(claim => string.Equals(claim.Type, ApiScopes.ClaimType, StringComparison.Ordinal))
            .Select(claim => claim.Value);

        if (ScopeSet.Contains(claimValues, requirement.Scope))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
