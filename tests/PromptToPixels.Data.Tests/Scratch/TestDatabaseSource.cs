namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>Where the connection string for the test database came from.</summary>
/// <remarks>
/// The source is kept so that a failed connection can name the place to fix, without showing the connection string.
/// </remarks>
public enum TestDatabaseSource
{
    /// <summary>The environment variable <c>ConnectionStrings__PromptToPixels</c>.</summary>
    EnvironmentVariable,

    /// <summary>The user secret <c>ConnectionStrings:PromptToPixels</c>.</summary>
    UserSecrets,
}
