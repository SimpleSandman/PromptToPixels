namespace PromptToPixels.Data.Tests.Schema;

/// <summary>The one fixed time of the schema tests and of the fixtures that apply the schema.</summary>
/// <remarks>
/// The runner reads no clock, so a test passes this time in and can compare the stored value with it. Every time column
/// of the test rows gets it too. It is kept here and nowhere else.
/// </remarks>
public static class FixedTime
{
    /// <summary>2026-01-02 03:04:05 UTC.</summary>
    public static DateTimeOffset Value { get; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
}
