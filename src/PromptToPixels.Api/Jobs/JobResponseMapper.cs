using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Jobs;

/// <summary>Turns a Domain job into the job body. Pure: it reads no clock and keeps no state.</summary>
/// <remarks>
/// <para>
/// The body always lists the three stages in the order refine, generate, caption, each taken from the job's stage of
/// that type, so a client can read them by position.
/// </para>
/// <para>
/// A stage's stored error text never enters the body. A failed job gets one of the fixed sentences of
/// <see cref="FailureMessages"/> instead.
/// </para>
/// </remarks>
public static class JobResponseMapper
{
    // The order of the stages in the body.
    private static readonly StageType[] StageOrder = [StageType.Refine, StageType.Generate, StageType.Caption];

    /// <summary>Maps a job to its body.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The body, with the original prompt as <c>prompt</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    public static JobResponse ToResponse(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);

        StageResponse[] stages = [.. StageOrder.Select(type => ToStageResponse(StageOf(job, type)))];

        return new JobResponse(
            job.Id,
            JobWireText.ToWire(job.Status),
            job.OriginalPrompt,
            job.Seed,
            job.WorkflowName,
            job.CreatedAt,
            job.CompletedAt,
            stages,
            FailureOf(job));
    }

    /// <summary>The whole milliseconds from a start to an end, cut and not rounded.</summary>
    /// <param name="startedAt">The start, or null.</param>
    /// <param name="completedAt">The end, or null.</param>
    /// <returns>
    /// Null when either time is null or the end is before the start. Otherwise the whole milliseconds between them, so
    /// 1,999 microseconds give 1, and equal times give 0.
    /// </returns>
    /// <remarks>
    /// A stage keeps the start of its latest attempt. So a stage that failed once and was then skipped shows a span that
    /// includes the wait before the skip, and a retried stage shows its last attempt only.
    /// </remarks>
    public static long? DurationMs(DateTimeOffset? startedAt, DateTimeOffset? completedAt)
    {
        if (startedAt is not { } start || completedAt is not { } end || end < start)
        {
            return null;
        }

        // Integer division of a non-negative tick count cuts toward zero, so the result is never rounded up.
        return (end - start).Ticks / TimeSpan.TicksPerMillisecond;
    }

    // The job's stage of a type. A job always holds exactly one stage of each type.
    private static JobStage StageOf(Job job, StageType type)
    {
        return job.Stages.Single(stage => stage.Type == type);
    }

    // One stage's body.
    private static StageResponse ToStageResponse(JobStage stage)
    {
        return new StageResponse(
            JobWireText.ToWire(stage.Type),
            JobWireText.ToWire(stage.Status),
            stage.AttemptCount,
            stage.StartedAt,
            stage.CompletedAt,
            DurationMs(stage.StartedAt, stage.CompletedAt));
    }

    // Null unless the job failed. Otherwise the first failed stage in body order decides the failure: one with an
    // out-of-scope reason is kind out_of_scope with that reason's sentence, any other is kind error. A failed job with no
    // failed stage, which only a restored job can be, is kind error with no stage.
    private static FailureResponse? FailureOf(Job job)
    {
        if (job.Status != JobStatus.Failed)
        {
            return null;
        }

        JobStage? failed = StageOrder
            .Select(type => StageOf(job, type))
            .FirstOrDefault(stage => stage.Status == StageStatus.Failed);

        if (failed is null)
        {
            return new FailureResponse(null, JobWireText.KindError, null, FailureMessages.Error);
        }

        if (failed.OutOfScopeReason is { } reason)
        {
            return new FailureResponse(
                JobWireText.ToWire(failed.Type),
                JobWireText.KindOutOfScope,
                JobWireText.ToWire(reason),
                FailureMessages.ForReason(reason));
        }

        return new FailureResponse(JobWireText.ToWire(failed.Type), JobWireText.KindError, null, FailureMessages.Error);
    }
}
