namespace PromptToPixels.Data.Jobs;

/// <summary>
/// Converts between the times of the Domain job and the <see cref="DateTime"/> values of the stored rows.
/// </summary>
/// <remarks>
/// <para>
/// The rows hold every time as a <see cref="DateTime"/> of kind Utc. The tests of this repository show that the
/// provider refuses a time of another kind on a save, and that it cuts a seventh decimal digit of the seconds.
/// </para>
/// <para>
/// <see cref="ToStored"/> cuts the digits below a microsecond itself, never rounding, so the value it returns is the
/// value the row holds. The job already keeps its own times in whole microseconds, so for those the cut changes
/// nothing. It matters for the update time, which comes from a clock and never passes through a job.
/// <see cref="FromStored"/> refuses a kind other than Utc, so a time that was never stored as one cannot pass as a
/// stored time.
/// </para>
/// </remarks>
public static class StoredTime
{
    /// <summary>
    /// Returns the same instant as a <see cref="DateTime"/> of kind Utc, with the digits below a microsecond cut, never
    /// rounded.
    /// </summary>
    /// <param name="time">The time, at any offset.</param>
    /// <returns>The time the row holds.</returns>
    public static DateTime ToStored(DateTimeOffset time)
    {
        long ticks = time.UtcTicks;
        return new DateTime(ticks - (ticks % TimeSpan.TicksPerMicrosecond), DateTimeKind.Utc);
    }

    /// <summary>Returns a stored time at offset zero, with the same ticks.</summary>
    /// <param name="time">A time read from a row. Its kind must be Utc.</param>
    /// <returns>The same instant at offset zero.</returns>
    /// <exception cref="InvalidOperationException">The kind of <paramref name="time"/> is not Utc.</exception>
    public static DateTimeOffset FromStored(DateTime time)
    {
        if (time.Kind != DateTimeKind.Utc)
        {
            throw new InvalidOperationException("A stored time must have the kind Utc.");
        }

        return new DateTimeOffset(time.Ticks, TimeSpan.Zero);
    }
}
