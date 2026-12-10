namespace PromptToPixels.Api.Jobs;

/// <summary>The body of <c>GET /jobs/{id}/artifacts</c>.</summary>
/// <remarks>
/// The route is a stub: the list is always empty. The shape of an artifact is not decided yet, so the element type is
/// <see cref="object"/> and promises nothing.
/// </remarks>
/// <param name="Artifacts">The job's artifacts. Always empty for now.</param>
public sealed record ArtifactsResponse(IReadOnlyList<object> Artifacts);
