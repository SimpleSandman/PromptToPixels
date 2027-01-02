namespace PromptToPixels.Api.Security;

/// <summary>The two settings of the token validation, read from the application's configuration.</summary>
/// <remarks>
/// Both are read once, at start, like the connection string, so a host without one of them fails at once with a message
/// that names the fix, instead of at the first request. No file of the repository holds a value for either of them, and
/// neither has a default: a guessed issuer or audience would decide whose tokens the API accepts.
/// </remarks>
/// <param name="Authority">The address of the identity provider whose tokens the API accepts.</param>
/// <param name="Audience">The audience that a token has to name.</param>
public sealed record AuthenticationSettings(string Authority, string Audience)
{
    /// <summary>The configuration key of <see cref="Authority"/>.</summary>
    public const string AuthorityKey = "Authentication:Authority";

    /// <summary>The configuration key of <see cref="Audience"/>.</summary>
    public const string AudienceKey = "Authentication:Audience";

    /// <summary>The message of the exception <see cref="Read"/> throws when no authority is set.</summary>
    public const string AuthorityNotConfiguredMessage =
        "The setting Authentication:Authority is not set. Set it as a user secret or as the environment variable"
        + " Authentication__Authority.";

    /// <summary>The message of the exception <see cref="Read"/> throws when no audience is set.</summary>
    public const string AudienceNotConfiguredMessage =
        "The setting Authentication:Audience is not set. Set it as a user secret or as the environment variable"
        + " Authentication__Audience.";

    /// <summary>Returns both settings, unchanged. The authority is checked first.</summary>
    /// <param name="configuration">The application's configuration. Must not be null.</param>
    /// <returns>The two values, as configured and not trimmed.</returns>
    /// <exception cref="InvalidOperationException">
    /// A value is missing, empty, or only white space. The message is <see cref="AuthorityNotConfiguredMessage"/> or
    /// <see cref="AudienceNotConfiguredMessage"/>.
    /// </exception>
    public static AuthenticationSettings Read(IConfiguration configuration)
    {
        string authority = ReadRequired(configuration, AuthorityKey, AuthorityNotConfiguredMessage);
        string audience = ReadRequired(configuration, AudienceKey, AudienceNotConfiguredMessage);
        return new AuthenticationSettings(authority, audience);
    }

    // The value of a key, or an exception with the given message when it is missing, empty, or only white space.
    private static string ReadRequired(IConfiguration configuration, string key, string notConfiguredMessage)
    {
        string? value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(notConfiguredMessage);
        }

        return value;
    }
}
