namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Thrown when GPU counter data cannot give one adapter reading: the category or a counter is missing, a value is
/// negative, or no adapter (or more than one) is clearly the one in use.
/// </summary>
/// <remarks>
/// A malformed instance name is not reported this way. It stays the <see cref="FormatException"/> that
/// <see cref="GpuCounterInstanceName.SumByLuid"/> throws, so a broken name and unusable values can be told apart.
/// </remarks>
public sealed class GpuCounterDataException : Exception
{
    /// <summary>Creates the exception with a message that says what was wrong with the data.</summary>
    /// <param name="message">The reason, naming the counter, the instance, or the adapters involved.</param>
    public GpuCounterDataException(string message)
        : base(message)
    {
    }
}
