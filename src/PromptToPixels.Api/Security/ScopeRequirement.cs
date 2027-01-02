using Microsoft.AspNetCore.Authorization;

namespace PromptToPixels.Api.Security;

/// <summary>The authorization requirement that the caller's token holds one scope.</summary>
/// <remarks>
/// <see cref="ScopeAuthorizationHandler"/> decides it. The constructor refuses a text that no token could satisfy, so a
/// policy with such a text fails when it is built, and not as a 403 for every caller.
/// </remarks>
public sealed class ScopeRequirement : IAuthorizationRequirement
{
    /// <summary>A requirement for one scope.</summary>
    /// <param name="scope">The name of the scope, without a space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="scope"/> is empty, only white space, or holds a space.
    /// </exception>
    public ScopeRequirement(string scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);

        // The space separates two scopes in a claim value, so a name that holds one could never equal an entry.
        if (scope.Contains(' '))
        {
            throw new ArgumentException("A scope name holds no space.", nameof(scope));
        }

        Scope = scope;
    }

    /// <summary>The name of the scope.</summary>
    public string Scope { get; }
}
