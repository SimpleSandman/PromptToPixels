namespace PromptToPixels.Domain.Processing;

/// <summary>The attempt failed with an error.</summary>
/// <remarks>
/// The job refuses a failure with no error text, so this outcome refuses one as soon as it is made: null throws
/// <see cref="ArgumentNullException"/>, and an empty or white-space text throws <see cref="ArgumentException"/>, from the
/// constructor and from <c>with</c>, each naming <see cref="Error"/>. The text is kept unchanged. <see cref="JobProcessor"/>
/// cleans it with <see cref="StageErrorText.Clean"/> before the job gets it.
/// </remarks>
/// <param name="Error">What went wrong.</param>
public sealed record StageFailed(string Error) : StageOutcome
{
    // This property replaces the one the compiler would generate, so it can refuse a blank text. It has two checks: the
    // initializer covers the constructor (it writes the backing field directly and skips the init accessor), and the init
    // accessor covers `with` (which never runs the initializer).

    /// <summary>What went wrong. Never null, empty, or only white space.</summary>
    public string Error
    {
        get;
        init => field = Checked(value, nameof(Error));
    } = Checked(Error, nameof(Error));

    // Returns the text unchanged, or throws when it is null, empty, or only white space.
    private static string Checked(string error, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error, paramName);
        return error;
    }
}
