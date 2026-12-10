namespace PromptToPixels.Api.Seeds;

/// <summary>Picks each seed at random from the shared random number generator.</summary>
/// <remarks>
/// It keeps no state of its own, so the API registers one instance for the whole application.
/// </remarks>
public sealed class RandomSeedSource : ISeedSource
{
    /// <inheritdoc/>
    public long Next()
    {
        return Random.Shared.NextInt64();
    }
}
