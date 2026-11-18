using System.Globalization;

namespace PromptToPixels.Harness.RoundTrip;

/// <summary>
/// Builds a run id from the time the run started: the UTC time as yyyyMMddTHHmmssZ, for example 20261117T153012Z.
/// </summary>
/// <remarks>
/// The id names the run's output files, so it uses only digits, "T", and "Z", sorts in time order as plain text, and
/// is the same on every machine. Fractions of a second are dropped, never rounded up, so an id never names a later second
/// than the one the run started in.
/// </remarks>
public static class RunId
{
    /// <summary>Returns <paramref name="startedAt"/>, converted to UTC, as yyyyMMddTHHmmssZ.</summary>
    /// <param name="startedAt">When the run started. Any offset is allowed; the id is always UTC.</param>
    /// <returns>The run id, 16 characters long.</returns>
    public static string FromUtc(DateTimeOffset startedAt)
    {
        // The invariant culture, so the machine's culture settings can't change the text of a file name.
        return startedAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    }
}
