namespace PromptToPixels.Api;

/// <summary>The limits the API sets on requests, beyond the server's own defaults.</summary>
/// <remarks>
/// A request body holds one job request: a prompt of at most 2,000 characters, a seed, and a workflow name. 64 KiB leaves
/// room for that with any JSON escaping, and is far below the server's default limit of 30,000,000 bytes, which is meant
/// for uploads this API does not take.
/// </remarks>
public static class ApiLimits
{
    /// <summary>The largest request body the server accepts, in bytes: 65,536.</summary>
    public const long MaxRequestBodyBytes = 65536;
}
