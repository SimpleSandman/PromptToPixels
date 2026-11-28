namespace PromptToPixels.Domain.Requests;

/// <summary>
/// The limits a request for a generation job must stay within.
/// </summary>
/// <remarks>
/// <see cref="Jobs.Job"/> does not apply these limits. They are checked by <see cref="JobRequestValidator"/>, so a limit can
/// change later and a job stored before the change still loads.
/// </remarks>
public static class JobRequestLimits
{
    /// <summary>
    /// The most <see cref="char"/> values a prompt may hold, counted as <see cref="string.Length"/> counts them.
    /// </summary>
    /// <remarks>
    /// <see cref="string.Length"/> counts <see cref="char"/> objects, not Unicode characters, and one Unicode character
    /// can take more than one <see cref="char"/>. The number 2,000 is a first choice, not a measured one.
    /// </remarks>
    public const int MaxPromptLength = 2000;

    /// <summary>The smallest seed a request may give.</summary>
    public const long MinSeed = 0;

    /// <summary>The largest seed a request may give, which is the largest <see cref="long"/>.</summary>
    public const long MaxSeed = long.MaxValue;
}
