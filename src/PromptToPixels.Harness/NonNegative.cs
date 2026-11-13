namespace PromptToPixels.Harness;

/// <summary>
/// Checks for readings that can never be negative: byte counts, durations, and iteration numbers.
/// </summary>
/// <remarks>
/// A negative reading can only come from a bug in the code that measured it, so the records that hold readings call
/// these checks and fail as soon as the value is set, naming the property. Null passes, because it means "not measured".
/// Each method returns its argument, so it works both in a property initializer and in an init accessor.
/// It sits in the root namespace so <c>Measurements</c> and <c>Thresholds</c> can both use it without a using directive.
/// </remarks>
internal static class NonNegative
{
    /// <summary>Returns <paramref name="value"/>, or throws if it is negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than zero.</exception>
    public static int Require(int value, string paramName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
        return value;
    }

    /// <summary>Returns <paramref name="value"/>, or throws if it is negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than zero.</exception>
    public static long Require(long value, string paramName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
        return value;
    }

    /// <summary>Returns <paramref name="value"/>, or throws if it is present and negative. Null passes.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than zero.</exception>
    public static long? Require(long? value, string paramName)
    {
        return value is long present ? Require(present, paramName) : null;
    }

    /// <summary>Returns <paramref name="value"/>, or throws if it is present and below zero. Null passes.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than <see cref="TimeSpan.Zero"/>.</exception>
    public static TimeSpan? Require(TimeSpan? value, string paramName)
    {
        // TimeSpan is not a numeric type, so ThrowIfNegative doesn't apply. ThrowIfLessThan compares with zero instead.
        if (value is TimeSpan present)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(present, TimeSpan.Zero, paramName);
        }

        return value;
    }
}