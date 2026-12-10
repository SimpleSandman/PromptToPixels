namespace PromptToPixels.Api;

/// <summary>Reads the connection string of the job database from the application's configuration.</summary>
/// <remarks>
/// The value is read once, at start, so a host without it fails at once with a message that names the fix, instead of
/// at the first request. The message is a constant and never holds a value, because a connection string holds a
/// password.
/// </remarks>
public static class DatabaseSettings
{
    /// <summary>The name of the connection string, read from the key <c>ConnectionStrings:PromptToPixels</c>.</summary>
    public const string ConnectionStringName = "PromptToPixels";

    /// <summary>The message of the exception <see cref="ReadConnectionString"/> throws when no value is set.</summary>
    public const string NotConfiguredMessage =
        "The connection string ConnectionStrings:PromptToPixels is not set. Set it as a user secret or as the environment"
        + " variable ConnectionStrings__PromptToPixels.";

    /// <summary>Returns the connection string named <see cref="ConnectionStringName"/>, unchanged.</summary>
    /// <param name="configuration">The application's configuration. Must not be null.</param>
    /// <returns>The connection string, as configured and not trimmed.</returns>
    /// <exception cref="InvalidOperationException">
    /// The value is missing, empty, or only white space. The message is <see cref="NotConfiguredMessage"/>.
    /// </exception>
    public static string ReadConnectionString(IConfiguration configuration)
    {
        string? value = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(NotConfiguredMessage);
        }

        return value;
    }
}
