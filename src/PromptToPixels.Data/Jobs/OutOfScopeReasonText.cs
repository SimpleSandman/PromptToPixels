using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// The stored text of each <see cref="OutOfScopeReason"/>, as the <c>out_of_scope_reason</c> column of
/// <c>job_stages</c> holds it.
/// </summary>
/// <remarks>
/// Each direction is an explicit switch with the texts written out, so renaming a member of the enum changes no stored
/// text, and a text is never parsed by a member's name. The texts are the lower-case values that the schema script
/// allows, with an underscore between words.
/// </remarks>
public static class OutOfScopeReasonText
{
    /// <summary>Returns the stored text of a reason: <c>content_rating</c> or <c>real_person</c>.</summary>
    /// <param name="value">The reason.</param>
    /// <returns>The stored text.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToStored(OutOfScopeReason value)
    {
        return value switch
        {
            OutOfScopeReason.ContentRating => "content_rating",
            OutOfScopeReason.RealPerson => "real_person",
            _ => throw new InvalidOperationException("The out-of-scope reason has no stored text."),
        };
    }

    /// <summary>
    /// Returns the reason that a stored text names. The whole text must equal one of the two texts, case included.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="text"/> is not one of the two texts.</exception>
    public static OutOfScopeReason FromStored(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text switch
        {
            "content_rating" => OutOfScopeReason.ContentRating,
            "real_person" => OutOfScopeReason.RealPerson,
            _ => throw new InvalidOperationException("The stored text is not an out-of-scope reason."),
        };
    }
}
