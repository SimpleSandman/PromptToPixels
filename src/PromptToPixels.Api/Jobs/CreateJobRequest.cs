namespace PromptToPixels.Api.Jobs;

/// <summary>The body of <c>POST /jobs</c>: the prompt, and an optional seed and workflow name.</summary>
/// <remarks>
/// Every member is nullable, so a missing or null member reaches the validator, which says what is wrong with it,
/// instead of failing in the JSON reader.
/// </remarks>
/// <param name="Prompt">The client's text. Required by the validator.</param>
/// <param name="Seed">The seed, or null to let the API pick one.</param>
/// <param name="WorkflowName">The workflow name, or null for the default.</param>
public sealed record CreateJobRequest(string? Prompt, long? Seed, string? WorkflowName);
