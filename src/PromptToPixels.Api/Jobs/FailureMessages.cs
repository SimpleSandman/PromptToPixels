using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Jobs;

/// <summary>The fixed sentences that tell a client why a job failed.</summary>
/// <remarks>
/// The sentences are constants, so no stored error text, which can come from a model or a tool, ever reaches a client.
/// </remarks>
public static class FailureMessages
{
    /// <summary>The sentence for <see cref="OutOfScopeReason.ContentRating"/>.</summary>
    public const string ContentRating = "The request asks for content outside the safe rating.";

    /// <summary>The sentence for <see cref="OutOfScopeReason.RealPerson"/>.</summary>
    public const string RealPerson = "The request presents its subject as a real person.";

    /// <summary>The sentence for every failure that is not out of scope.</summary>
    public const string Error = "The image could not be generated.";

    /// <summary>Returns the sentence of an out-of-scope reason.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns><see cref="ContentRating"/> or <see cref="RealPerson"/>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="reason"/> is not a member of the enum.</exception>
    public static string ForReason(OutOfScopeReason reason)
    {
        return reason switch
        {
            OutOfScopeReason.ContentRating => ContentRating,
            OutOfScopeReason.RealPerson => RealPerson,
            _ => throw new InvalidOperationException("The out-of-scope reason has no sentence."),
        };
    }
}
