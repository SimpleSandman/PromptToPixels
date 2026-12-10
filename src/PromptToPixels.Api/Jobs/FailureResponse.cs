namespace PromptToPixels.Api.Jobs;

/// <summary>Why a failed job failed, in the job body.</summary>
/// <remarks>
/// The message is one of the fixed sentences of <see cref="FailureMessages"/>. The error text a stage stored is never
/// part of it, because that text can come from a model or a tool.
/// </remarks>
/// <param name="Stage">The stage that failed, or null when no stage is marked failed.</param>
/// <param name="Kind"><c>out_of_scope</c> for a request judged outside the content scope, otherwise <c>error</c>.</param>
/// <param name="Reason">The out-of-scope reason, or null for kind <c>error</c>.</param>
/// <param name="Message">A fixed sentence for the client.</param>
public sealed record FailureResponse(string? Stage, string Kind, string? Reason, string Message);
