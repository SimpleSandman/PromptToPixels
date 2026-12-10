namespace PromptToPixels.Domain.Requests;

/// <summary>
/// One problem of a request for a generation job: the value it is about and the rule it broke.
/// </summary>
/// <remarks>
/// A failure holds no sentence and none of the client's text. The wording shown to a client belongs to the code that
/// presents the failure, which is in PromptToPixels.Api. Two failures are equal exactly when both the field and the
/// rule are equal.
/// </remarks>
/// <param name="Field">The value the failure is about.</param>
/// <param name="Rule">The rule the value broke.</param>
public readonly record struct RequestValidationFailure(RequestField Field, RequestRule Rule);
