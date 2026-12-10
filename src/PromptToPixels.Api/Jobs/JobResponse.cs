namespace PromptToPixels.Api.Jobs;

/// <summary>The body of a job, as <c>POST /jobs</c> and <c>GET /jobs/{id}</c> return it.</summary>
/// <remarks>
/// Every fixed value is a string of this API's own, from <see cref="JobWireText"/>, never an enum, so renaming a member
/// of a Domain enum cannot change the wire.
/// </remarks>
/// <param name="Id">The job's id.</param>
/// <param name="Status">The job's status: queued, running, succeeded, failed, or cancelled.</param>
/// <param name="Prompt">The original prompt, exactly as it was given.</param>
/// <param name="Seed">The seed for image generation.</param>
/// <param name="WorkflowName">The name of the workflow.</param>
/// <param name="CreatedAt">When the job was created, at offset zero.</param>
/// <param name="CompletedAt">When the job ended, or null while it has not.</param>
/// <param name="Stages">The three stages, always in the order refine, generate, caption.</param>
/// <param name="Failure">Why the job failed, or null unless its status is failed.</param>
public sealed record JobResponse(
    Guid Id,
    string Status,
    string Prompt,
    long Seed,
    string WorkflowName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<StageResponse> Stages,
    FailureResponse? Failure);
