using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Domain.Processing;

/// <summary>The attempt judged the request to be outside the content scope.</summary>
/// <remarks>
/// A reason that is neither <see cref="OutOfScopeReason.ContentRating"/> nor <see cref="OutOfScopeReason.RealPerson"/>
/// throws <see cref="ArgumentOutOfRangeException"/> naming <see cref="Reason"/>, from the constructor and from
/// <c>with</c>, so a value outside the enum cannot reach the job. Only the Refine stage may be flagged, and the job itself
/// refuses a flag for another stage.
/// </remarks>
/// <param name="Reason">Why the request is out of scope.</param>
public sealed record StageFlagged(OutOfScopeReason Reason) : StageOutcome
{
    // This property replaces the one the compiler would generate, so it can refuse a value outside the enum. The
    // initializer covers the constructor, and the init accessor covers `with`, as in StageFailed.

    /// <summary>Why the request is out of scope. Always a member of the enum.</summary>
    public OutOfScopeReason Reason
    {
        get;
        init => field = Checked(value, nameof(Reason));
    } = Checked(Reason, nameof(Reason));

    // Returns the reason unchanged, or throws when it is not one of the two members. The pattern names both members, so
    // a value outside the enum never passes as one of them.
    private static OutOfScopeReason Checked(OutOfScopeReason reason, string paramName)
    {
        return reason is OutOfScopeReason.ContentRating or OutOfScopeReason.RealPerson
            ? reason
            : throw new ArgumentOutOfRangeException(paramName, reason, "Unknown out-of-scope reason.");
    }
}
