namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Compares the database a host would use with the scratch database a test made, so that no test sends a request to a
/// host that reads the developer's own database.
/// </summary>
/// <remarks>
/// It compares database names only. A name is not a secret, so the message of <see cref="Ensure"/> may hold both names,
/// and it holds nothing else from a connection string.
/// </remarks>
public static class DatabaseNameGuard
{
    /// <summary>True only when both names are not empty and are equal, compared ordinally.</summary>
    /// <param name="hostDatabaseName">The database name the host's connection reports, or null.</param>
    /// <param name="scratchDatabaseName">The name of the test's scratch database.</param>
    /// <returns>Whether the host uses the scratch database.</returns>
    public static bool Matches(string? hostDatabaseName, string scratchDatabaseName)
    {
        return !string.IsNullOrEmpty(hostDatabaseName)
            && !string.IsNullOrEmpty(scratchDatabaseName)
            && string.Equals(hostDatabaseName, scratchDatabaseName, StringComparison.Ordinal);
    }

    /// <summary>Returns when <see cref="Matches"/> is true, and throws otherwise.</summary>
    /// <param name="hostDatabaseName">The database name the host's connection reports, or null.</param>
    /// <param name="scratchDatabaseName">The name of the test's scratch database.</param>
    /// <exception cref="InvalidOperationException">The names do not match. The message names both and nothing else.</exception>
    public static void Ensure(string? hostDatabaseName, string scratchDatabaseName)
    {
        if (!Matches(hostDatabaseName, scratchDatabaseName))
        {
            throw new InvalidOperationException(
                "The host would use the database '" + (hostDatabaseName ?? "(none)") + "', not the scratch database '"
                + scratchDatabaseName + "'. The host was not handed out.");
        }
    }
}
