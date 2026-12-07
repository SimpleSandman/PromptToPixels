using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// The stored text of each <see cref="StageType"/>, as the <c>stage_type</c> column of <c>job_stages</c> and of an entry
/// about a stage holds it.
/// </summary>
/// <remarks>
/// Each direction is an explicit switch with the texts written out, so renaming a member of the enum changes no stored
/// text, and a text is never parsed by a member's name. The texts are the lower-case values that the schema script
/// allows.
/// </remarks>
public static class StageTypeText
{
    /// <summary>Returns the stored text of a stage type: <c>refine</c>, <c>generate</c>, or <c>caption</c>.</summary>
    /// <param name="value">The stage type.</param>
    /// <returns>The stored text.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToStored(StageType value)
    {
        return value switch
        {
            StageType.Refine => "refine",
            StageType.Generate => "generate",
            StageType.Caption => "caption",
            _ => throw new InvalidOperationException("The stage type has no stored text."),
        };
    }

    /// <summary>
    /// Returns the stage type that a stored text names. The whole text must equal one of the three texts, case included.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The stage type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="text"/> is not one of the three texts.</exception>
    public static StageType FromStored(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text switch
        {
            "refine" => StageType.Refine,
            "generate" => StageType.Generate,
            "caption" => StageType.Caption,
            _ => throw new InvalidOperationException("The stored text is not a stage type."),
        };
    }
}
