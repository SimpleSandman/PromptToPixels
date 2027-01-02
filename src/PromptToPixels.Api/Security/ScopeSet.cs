namespace PromptToPixels.Api.Security;

/// <summary>Tells whether the values of a token's scope claims hold a scope.</summary>
/// <remarks>
/// A pure function, apart from the authorization handler that calls it, so each rule can be tested without a request. One
/// claim can hold several scopes with spaces between them, and a token can arrive with one claim or with several: every
/// value is split and every entry is looked at, so both forms give the same answer.
/// </remarks>
public static class ScopeSet
{
    // The one character that separates two scopes in a claim value.
    private const char Separator = ' ';

    /// <summary>Returns whether one entry of the values equals the scope.</summary>
    /// <param name="claimValues">The values of the token's scope claims.</param>
    /// <param name="scope">The scope to look for.</param>
    /// <returns>
    /// True exactly when a value, split at the space and at no other character, has an entry that equals
    /// <paramref name="scope"/> in an ordinal compare. An empty entry is ignored.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="claimValues"/> or <paramref name="scope"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="scope"/> is empty or only white space.</exception>
    public static bool Contains(IEnumerable<string> claimValues, string scope)
    {
        ArgumentNullException.ThrowIfNull(claimValues);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);

        // Entries are not trimmed: a tab or another white space character is a part of its entry.
        return claimValues
            .SelectMany(value => value.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
            .Any(entry => string.Equals(entry, scope, StringComparison.Ordinal));
    }
}
