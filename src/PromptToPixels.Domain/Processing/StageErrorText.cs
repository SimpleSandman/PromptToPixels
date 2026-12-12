namespace PromptToPixels.Domain.Processing;

/// <summary>
/// Turns the error text of a failed attempt into the text a job stores as a stage's last error.
/// </summary>
/// <remarks>
/// <para>
/// An error text can come from a model, a tool, or an exception, so its length and its characters are not known in
/// advance. Two reasons of this design shape the cleaning. The stored error text has no length limit of its own, so this
/// class sets one. And the job repository stores jobs in PostgreSQL, whose character types cannot store the character
/// with code zero, so that character is replaced before the job gets the text.
/// </para>
/// <para>
/// <see cref="Clean"/> does not repair a text that already holds half of a surrogate pair. It only makes sure that its
/// own cut never splits a pair.
/// </para>
/// </remarks>
public static class StageErrorText
{
    /// <summary>The most <see cref="char"/> values a cleaned text holds.</summary>
    public const int MaxLength = 1000;

    /// <summary>The text that stands in for an error text that is null, empty, or only white space.</summary>
    public const string NoText = "The stage failed and gave no error text.";

    // The character with code zero, built from its number so the source stays ASCII.
    private const char NullCharacter = (char)0;

    /// <summary>Cleans an error text so that a job can store it.</summary>
    /// <param name="text">The error text, or null.</param>
    /// <returns>
    /// <see cref="NoText"/> for null. Otherwise the text with each character of code zero replaced by <c>?</c>, then cut
    /// to its first <see cref="MaxLength"/> characters when it is longer, or to one character fewer when the last kept
    /// character would be the first half of a surrogate pair. When that result is empty or only white space,
    /// <see cref="NoText"/>. No other character changes.
    /// </returns>
    public static string Clean(string? text)
    {
        if (text is null)
        {
            return NoText;
        }

        // The replacement keeps the length, so the cut below sees the same positions as the original text.
        string cleaned = text.Replace(NullCharacter, '?');

        if (cleaned.Length > MaxLength)
        {
            // A high surrogate is the first half of a pair. Keeping it without its second half would split the pair, so
            // the cut drops the whole pair instead.
            int length = char.IsHighSurrogate(cleaned[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            cleaned = cleaned[..length];
        }

        // Checked after the cut, so a long text whose kept part is only white space also gets the fixed text.
        return string.IsNullOrWhiteSpace(cleaned) ? NoText : cleaned;
    }
}
