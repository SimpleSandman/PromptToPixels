namespace PromptToPixels.Api.Seeds;

/// <summary>Gives a seed for a job whose request names none.</summary>
/// <remarks>
/// An interface, so that a test can swap in a source with a known value and count the calls, while the API itself picks
/// a random seed.
/// </remarks>
public interface ISeedSource
{
    /// <summary>Returns a seed from 0 up to the largest <see cref="long"/>.</summary>
    /// <returns>A seed that is never negative.</returns>
    long Next();
}
