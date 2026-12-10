using PromptToPixels.Domain.Requests;

namespace PromptToPixels.Api.Requests;

/// <summary>
/// The keys and sentences of the 400 for a refused job request, and the conversion of the validator's failures into the
/// errors of that 400.
/// </summary>
/// <remarks>
/// The Domain validator returns a field and a rule, never a sentence, so the wording belongs here. Every key and
/// sentence is a constant: none holds the client's text. <see cref="Key"/> and <see cref="Message"/> are explicit
/// switches, so renaming an enum member changes nothing a client reads.
/// </remarks>
public static class RequestValidationErrors
{
    /// <summary>The key of the prompt's errors.</summary>
    public const string PromptKey = "prompt";

    /// <summary>The key of the seed's errors.</summary>
    public const string SeedKey = "seed";

    /// <summary>The key of the workflow name's errors.</summary>
    public const string WorkflowNameKey = "workflowName";

    /// <summary>The sentence of <see cref="RequestRule.PromptMissing"/>.</summary>
    public const string PromptMissing = "A prompt is required.";

    /// <summary>The sentence of <see cref="RequestRule.PromptTooLong"/>.</summary>
    public const string PromptTooLong = "The prompt is longer than 2,000 characters.";

    /// <summary>The sentence of <see cref="RequestRule.PromptHasNullCharacter"/>.</summary>
    public const string PromptHasNullCharacter = "The prompt holds a character that cannot be stored.";

    /// <summary>The sentence of <see cref="RequestRule.PromptHasRatingTag"/>.</summary>
    public const string PromptHasRatingTag = "The prompt holds a rating tag that is outside the content scope.";

    /// <summary>The sentence of <see cref="RequestRule.SeedOutOfRange"/>.</summary>
    public const string SeedOutOfRange = "The seed must be between 0 and 9223372036854775807.";

    /// <summary>The sentence of <see cref="RequestRule.WorkflowNameUnknown"/>.</summary>
    public const string WorkflowNameUnknown = "The workflow name is not one of the supported names.";

    /// <summary>Returns the error key of a request field.</summary>
    /// <param name="field">The field.</param>
    /// <returns><see cref="PromptKey"/>, <see cref="SeedKey"/>, or <see cref="WorkflowNameKey"/>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="field"/> is not a member of the enum.</exception>
    public static string Key(RequestField field)
    {
        return field switch
        {
            RequestField.Prompt => PromptKey,
            RequestField.Seed => SeedKey,
            RequestField.WorkflowName => WorkflowNameKey,
            _ => throw new InvalidOperationException("The request field has no error key."),
        };
    }

    /// <summary>Returns the sentence of a broken rule.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The rule's sentence.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="rule"/> is not a member of the enum.</exception>
    public static string Message(RequestRule rule)
    {
        return rule switch
        {
            RequestRule.PromptMissing => PromptMissing,
            RequestRule.PromptTooLong => PromptTooLong,
            RequestRule.PromptHasNullCharacter => PromptHasNullCharacter,
            RequestRule.PromptHasRatingTag => PromptHasRatingTag,
            RequestRule.SeedOutOfRange => SeedOutOfRange,
            RequestRule.WorkflowNameUnknown => WorkflowNameUnknown,
            _ => throw new InvalidOperationException("The request rule has no sentence."),
        };
    }

    /// <summary>Groups the failures by field into the errors of a validation problem.</summary>
    /// <param name="failures">The validator's failures, in its order.</param>
    /// <returns>
    /// One key for each failing field, with that field's sentences in the order of the list. Empty for an empty list.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="failures"/> is null.</exception>
    public static Dictionary<string, string[]> ToErrors(IReadOnlyList<RequestValidationFailure> failures)
    {
        ArgumentNullException.ThrowIfNull(failures);

        Dictionary<string, List<string>> grouped = new(StringComparer.Ordinal);
        foreach (RequestValidationFailure failure in failures)
        {
            string key = Key(failure.Field);
            if (!grouped.TryGetValue(key, out List<string>? messages))
            {
                messages = [];
                grouped.Add(key, messages);
            }

            messages.Add(Message(failure.Rule));
        }

        return grouped.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
    }
}
