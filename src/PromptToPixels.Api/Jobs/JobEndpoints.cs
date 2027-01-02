using Microsoft.AspNetCore.Http.HttpResults;

using PromptToPixels.Api.Requests;
using PromptToPixels.Api.Security;
using PromptToPixels.Api.Seeds;
using PromptToPixels.Domain.Jobs;
using PromptToPixels.Domain.Requests;

namespace PromptToPixels.Api.Jobs;

/// <summary>The job routes of the API, and their handlers.</summary>
/// <remarks>
/// <para>
/// Every handler is a static, named method, so a test or a reader finds it by name. No handler catches an exception: an
/// exception from the repository leaves the handler, and the exception handler that <c>Program.cs</c> adds writes the
/// 500. No handler writes a log line of its own.
/// </para>
/// <para>
/// A body that cannot be read, a wrong content type, and an id that is not a GUID are answered by parameter binding
/// before a handler runs. The status code pages give those answers their problem details body.
/// </para>
/// </remarks>
public static class JobEndpoints
{
    /// <summary>The route name of <c>GET /jobs/{id}</c>, which the 202 of <c>POST /jobs</c> links to.</summary>
    public const string GetJobRouteName = "GetJob";

    /// <summary>Maps the three job routes under <c>/jobs</c>.</summary>
    /// <param name="endpoints">The application's route builder.</param>
    /// <returns><paramref name="endpoints"/>, so that calls can be chained.</returns>
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder jobs = endpoints.MapGroup("/jobs");

        // Each route names the policy of the scope it needs, which is checked before its handler runs.
        jobs.MapPost("/", CreateJobAsync).RequireAuthorization(ApiScopes.JobsWrite);

        // No route constraint on the id: a constraint that fails gives 404, and an id that is not a GUID is a bad
        // request, so the parameter's own parsing answers it with 400.
        jobs.MapGet("/{id}", GetJobAsync).WithName(GetJobRouteName).RequireAuthorization(ApiScopes.JobsRead);
        jobs.MapGet("/{id}/artifacts", GetJobArtifactsAsync).RequireAuthorization(ApiScopes.JobsRead);

        return endpoints;
    }

    /// <summary>Validates a job request, creates and stores the job, and links to it.</summary>
    /// <param name="request">The request body.</param>
    /// <param name="repository">The job store.</param>
    /// <param name="seeds">The seed of a request that names none.</param>
    /// <param name="clock">The creation time.</param>
    /// <param name="cancellationToken">Cancels the store when the request is aborted.</param>
    /// <returns>
    /// A validation problem with every broken rule, or 202 with the job body and a <c>Location</c> that points to
    /// <c>GET /jobs/{id}</c>.
    /// </returns>
    public static async Task<Results<AcceptedAtRoute<JobResponse>, ValidationProblem>> CreateJobAsync(
        CreateJobRequest request,
        IJobRepository repository,
        ISeedSource seeds,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<RequestValidationFailure> failures = JobRequestValidator.Validate(
            request.Prompt,
            request.Seed,
            request.WorkflowName,
            WorkflowNames.All);
        if (failures.Count > 0)
        {
            return TypedResults.ValidationProblem(RequestValidationErrors.ToErrors(failures));
        }

        long seed = request.Seed ?? seeds.Next();
        string workflowName = request.WorkflowName ?? WorkflowNames.Default;

        // One read of the clock. The job keeps the time in whole microseconds.
        DateTimeOffset createdAt = clock.GetUtcNow();

        // The validator refuses a null prompt, so the prompt is set here.
        Job job = Job.Create(request.Prompt!, seed, workflowName, createdAt);
        await repository.AddAsync(job, cancellationToken);

        return TypedResults.AcceptedAtRoute(
            JobResponseMapper.ToResponse(job),
            GetJobRouteName,
            new RouteValueDictionary { ["id"] = job.Id });
    }

    /// <summary>Loads one job.</summary>
    /// <param name="id">The job's id, from the route.</param>
    /// <param name="repository">The job store.</param>
    /// <param name="cancellationToken">Cancels the load when the request is aborted.</param>
    /// <returns>404 when no job has the id, otherwise 200 with the job body.</returns>
    public static async Task<Results<Ok<JobResponse>, NotFound>> GetJobAsync(
        Guid id,
        IJobRepository repository,
        CancellationToken cancellationToken)
    {
        Job? job = await repository.GetAsync(id, cancellationToken);
        if (job is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(JobResponseMapper.ToResponse(job));
    }

    /// <summary>Lists a job's artifacts. A stub: the list is always empty.</summary>
    /// <param name="id">The job's id, from the route.</param>
    /// <param name="repository">The job store.</param>
    /// <param name="cancellationToken">Cancels the load when the request is aborted.</param>
    /// <returns>404 when no job has the id, otherwise 200 with an empty list.</returns>
    public static async Task<Results<Ok<ArtifactsResponse>, NotFound>> GetJobArtifactsAsync(
        Guid id,
        IJobRepository repository,
        CancellationToken cancellationToken)
    {
        Job? job = await repository.GetAsync(id, cancellationToken);
        if (job is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new ArtifactsResponse([]));
    }
}
