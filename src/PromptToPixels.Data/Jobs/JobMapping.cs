using PromptToPixels.Domain.Jobs;

using StoredJob = PromptToPixels.Data.Persistence.Job;
using StoredJobEvent = PromptToPixels.Data.Persistence.JobEvent;
using StoredJobStage = PromptToPixels.Data.Persistence.JobStage;

namespace PromptToPixels.Data.Jobs;

/// <summary>
/// Maps between the Domain job and its stored rows: new rows for a job that was never stored, entry rows for its
/// pending entries, a snapshot from loaded rows, and the changes of a job copied onto loaded rows.
/// </summary>
/// <remarks>
/// <para>
/// The entities of the generated model have the same names as the Domain types, so this file names them through the
/// aliases <c>StoredJob</c>, <c>StoredJobStage</c>, and <c>StoredJobEvent</c>, and the plain names always mean the
/// Domain types. Enum values go through the four text classes and times through <see cref="StoredTime"/>.
/// </para>
/// <para>
/// No method assigns one of the six payload properties of a stage row (<c>Engine</c>, <c>EngineVersion</c>,
/// <c>ModelName</c>, <c>Input</c>, <c>Output</c>, <c>Metrics</c>), because the job has no such values. The type is
/// public so that its tests can call it directly.
/// </para>
/// </remarks>
public static class JobMapping
{
    // The one message of Apply's refusal. It holds no stored value.
    private const string StageRowsMismatch =
        "The stored rows do not hold exactly one stage row for each stage of the job.";

    /// <summary>
    /// Builds the rows of a job that was never stored: a job row with every value of the job and its three stage rows in
    /// <c>JobStages</c>. <c>Xmin</c> stays 0 and the six payload properties stay null.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="updatedAt">The update time of the job row, of kind Utc.</param>
    /// <returns>A new job row that no context tracks yet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> is null.</exception>
    public static StoredJob ToNewRows(Job job, DateTime updatedAt)
    {
        ArgumentNullException.ThrowIfNull(job);

        StoredJob row = new()
        {
            Id = job.Id,
            Status = JobStatusText.ToStored(job.Status),
            OriginalPrompt = job.OriginalPrompt,
            Seed = job.Seed,
            WorkflowName = job.WorkflowName,
            RequestedBy = job.RequestedBy,
            CreatedAt = StoredTime.ToStored(job.CreatedAt),
            CompletedAt = ToStoredOrNull(job.CompletedAt),
            UpdatedAt = updatedAt,
        };

        // Each stage row carries the job's id as a value, so it is complete before a context tracks it.
        foreach (JobStage stage in job.Stages)
        {
            row.JobStages.Add(new StoredJobStage
            {
                JobId = job.Id,
                StageType = StageTypeText.ToStored(stage.Type),
                Sequence = stage.Sequence,
                Status = StageStatusText.ToStored(stage.Status),
                AttemptCount = stage.AttemptCount,
                LastError = stage.LastError,
                OutOfScopeReason = ReasonToStoredOrNull(stage.OutOfScopeReason),
                StartedAt = ToStoredOrNull(stage.StartedAt),
                CompletedAt = ToStoredOrNull(stage.CompletedAt),
            });
        }

        return row;
    }

    /// <summary>
    /// Builds one entry row for each entry, in the same order, with the key columns set as values and no navigation
    /// assigned. <c>Id</c> stays 0, because the database gives it.
    /// </summary>
    /// <param name="jobId">The id of the job the entries belong to.</param>
    /// <param name="entries">The entries, oldest first.</param>
    /// <returns>A new list of entry rows, in the order of <paramref name="entries"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    /// <exception cref="InvalidOperationException">An entry is of a kind that has no stored form.</exception>
    public static IReadOnlyList<StoredJobEvent> ToEntryRows(Guid jobId, IReadOnlyList<JobEvent> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        StoredJobEvent[] rows = new StoredJobEvent[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            rows[i] = ToEntryRow(jobId, entries[i]);
        }

        return rows;
    }

    /// <summary>
    /// Reads a job row and its stage rows, in the order they come, as a snapshot for <see cref="Job.Restore"/>, with the
    /// token made from <c>Xmin</c>. It does not count the stages: <see cref="Job.Restore"/> checks the shape.
    /// </summary>
    /// <param name="row">The job row with its stage rows loaded.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// A text that a mapping does not know, or a time whose kind is not Utc.
    /// </exception>
    public static JobSnapshot ToSnapshot(StoredJob row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new JobSnapshot
        {
            Id = row.Id,
            Status = JobStatusText.FromStored(row.Status),
            OriginalPrompt = row.OriginalPrompt,
            Seed = row.Seed,
            WorkflowName = row.WorkflowName,
            RequestedBy = row.RequestedBy,
            CreatedAt = StoredTime.FromStored(row.CreatedAt),
            CompletedAt = FromStoredOrNull(row.CompletedAt),
            ConcurrencyToken = new ConcurrencyToken(row.Xmin),
            Stages = [.. row.JobStages.Select(ToStageSnapshot)],
        };
    }

    /// <summary>
    /// Copies the values of a job that can change onto its loaded rows, and assigns nothing else: on the job row the
    /// status, the end time, and the update time, and on each stage row the status, the attempt count, the last error,
    /// the reason, and the start and end times.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="row">The job's loaded row with its stage rows.</param>
    /// <param name="updatedAt">The update time of the job row, of kind Utc.</param>
    /// <exception cref="ArgumentNullException"><paramref name="job"/> or <paramref name="row"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The rows do not hold exactly one stage row for each of the job's stages. Nothing is assigned then.
    /// </exception>
    public static void Apply(Job job, StoredJob row, DateTime updatedAt)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(row);

        // Every stage row is found before anything is assigned, so rows that do not fit are left as they were.
        if (row.JobStages.Count != job.Stages.Count)
        {
            throw new InvalidOperationException(StageRowsMismatch);
        }

        StoredJobStage[] stageRows = new StoredJobStage[job.Stages.Count];
        for (int i = 0; i < job.Stages.Count; i++)
        {
            string stageType = StageTypeText.ToStored(job.Stages[i].Type);
            StoredJobStage[] matching =
            [
                .. row.JobStages.Where(stored => string.Equals(stored.StageType, stageType, StringComparison.Ordinal)),
            ];
            if (matching.Length != 1)
            {
                throw new InvalidOperationException(StageRowsMismatch);
            }

            stageRows[i] = matching[0];
        }

        // The fixed columns (the id, the prompt, the seed, the workflow name, the requester, the creation time, the stage
        // type, and the sequence) and the six payload properties are never assigned.
        row.Status = JobStatusText.ToStored(job.Status);
        row.CompletedAt = ToStoredOrNull(job.CompletedAt);
        row.UpdatedAt = updatedAt;

        for (int i = 0; i < job.Stages.Count; i++)
        {
            JobStage stage = job.Stages[i];
            StoredJobStage stageRow = stageRows[i];
            stageRow.Status = StageStatusText.ToStored(stage.Status);
            stageRow.AttemptCount = stage.AttemptCount;
            stageRow.LastError = stage.LastError;
            stageRow.OutOfScopeReason = ReasonToStoredOrNull(stage.OutOfScopeReason);
            stageRow.StartedAt = ToStoredOrNull(stage.StartedAt);
            stageRow.CompletedAt = ToStoredOrNull(stage.CompletedAt);
        }
    }

    // One entry row. An entry about the job holds job statuses and no stage type, and an entry about a stage holds the
    // stage type and stage statuses. Only the two key columns are set, never the navigations.
    private static StoredJobEvent ToEntryRow(Guid jobId, JobEvent entry)
    {
        return entry switch
        {
            JobStatusChanged change => new StoredJobEvent
            {
                JobId = jobId,
                StageType = null,
                FromStatus = JobStatusText.ToStored(change.From),
                ToStatus = JobStatusText.ToStored(change.To),
                OccurredAt = StoredTime.ToStored(change.OccurredAt),
                Message = change.Message,
            },
            StageStatusChanged change => new StoredJobEvent
            {
                JobId = jobId,
                StageType = StageTypeText.ToStored(change.Stage),
                FromStatus = StageStatusText.ToStored(change.From),
                ToStatus = StageStatusText.ToStored(change.To),
                OccurredAt = StoredTime.ToStored(change.OccurredAt),
                Message = change.Message,
            },
            _ => throw new InvalidOperationException("The entry is of a kind that has no stored form."),
        };
    }

    // One stage snapshot from a stage row. The sequence is not read, because Restore takes it from the stage type.
    private static StageSnapshot ToStageSnapshot(StoredJobStage stage)
    {
        return new StageSnapshot
        {
            Type = StageTypeText.FromStored(stage.StageType),
            Status = StageStatusText.FromStored(stage.Status),
            AttemptCount = stage.AttemptCount,
            LastError = stage.LastError,
            OutOfScopeReason = stage.OutOfScopeReason is { } reason ? OutOfScopeReasonText.FromStored(reason) : null,
            StartedAt = FromStoredOrNull(stage.StartedAt),
            CompletedAt = FromStoredOrNull(stage.CompletedAt),
        };
    }

    // A time to its stored form, or null for null.
    private static DateTime? ToStoredOrNull(DateTimeOffset? time)
    {
        return time is { } value ? StoredTime.ToStored(value) : null;
    }

    // A stored time to the job's form, or null for null.
    private static DateTimeOffset? FromStoredOrNull(DateTime? time)
    {
        return time is { } value ? StoredTime.FromStored(value) : null;
    }

    // A reason to its stored text, or null for null.
    private static string? ReasonToStoredOrNull(OutOfScopeReason? reason)
    {
        return reason is { } value ? OutOfScopeReasonText.ToStored(value) : null;
    }
}
