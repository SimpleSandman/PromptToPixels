using System.Globalization;

namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// A generation job: the original prompt and its settings, three stages that run in order, and the rules that move the
/// job from <see cref="JobStatus.Queued"/> to a final status.
/// </summary>
/// <remarks>
/// <para>
/// Every change goes through a method of this class. Each method checks everything before it changes anything, so a call
/// that throws leaves the job as it was. Every status change, of the job or of a stage, adds exactly one entry to
/// <see cref="PendingEvents"/>.
/// </para>
/// <para>
/// The job never reads a clock and never creates a random value of its own. Every time comes in as an argument, is kept
/// at offset zero and in whole microseconds, its digits below a microsecond cut and never rounded, and is never compared
/// with another time. The only random data is what <see cref="Guid.CreateVersion7(DateTimeOffset)"/> puts in the id.
/// </para>
/// <para>
/// A stored job keeps its times in whole microseconds, so a job that kept a finer time would not equal its own stored
/// form. A time named in a member's comment, such as the time a stage ends at, means that time in the form the job
/// keeps.
/// </para>
/// </remarks>
public sealed class Job
{
    // The fixed order of the stages. A stage's sequence is its place in this list, counted from 1, so the sequence always
    // comes from the stage type. Create builds the stages in this order, and Restore sorts a snapshot's stages by it.
    private static readonly StageType[] StageOrder = [StageType.Refine, StageType.Generate, StageType.Caption];

    // The stages in sequence order. The list never changes its length. Only the stages in it change.
    private readonly List<JobStage> _stages;

    // The status changes recorded since the job was created, rebuilt, or last saved, oldest first.
    private readonly List<JobEvent> _pendingEvents = [];

    // Create and Restore are the only callers. Every value arrives already checked, every time already at offset zero
    // and in whole microseconds, and the stages already in sequence order.
    private Job(
        Guid id,
        JobStatus status,
        string originalPrompt,
        long seed,
        string workflowName,
        string? requestedBy,
        DateTimeOffset createdAt,
        DateTimeOffset? completedAt,
        ConcurrencyToken? concurrencyToken,
        List<JobStage> stages)
    {
        Id = id;
        Status = status;
        OriginalPrompt = originalPrompt;
        Seed = seed;
        WorkflowName = workflowName;
        RequestedBy = requestedBy;
        CreatedAt = createdAt;
        CompletedAt = completedAt;
        ConcurrencyToken = concurrencyToken;
        _stages = stages;

        // One read-only view of each list, made once. A caller can read the lists but cannot change them.
        Stages = _stages.AsReadOnly();
        PendingEvents = _pendingEvents.AsReadOnly();
    }

    /// <summary>
    /// The job's id, a version 7 <see cref="Guid"/> made from the creation time, so a job has its id before it is stored.
    /// </summary>
    public Guid Id { get; }

    /// <summary>Where the job stands as a whole.</summary>
    public JobStatus Status { get; private set; }

    /// <summary>The original prompt, exactly as it was given.</summary>
    public string OriginalPrompt { get; }

    /// <summary>The seed for image generation. Never negative.</summary>
    public long Seed { get; }

    /// <summary>The name of the workflow to run. The job does not check that such a workflow exists.</summary>
    public string WorkflowName { get; }

    /// <summary>
    /// Who asked for the job, or null. <see cref="Create"/> leaves it null, and <see cref="Restore"/> takes it from the
    /// snapshot.
    /// </summary>
    public string? RequestedBy { get; }

    /// <summary>When the job was created, at offset zero.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>When the job ended, at offset zero, or null while it has not ended.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>
    /// The token of the latest save, or null for a job that was never saved. Only <see cref="MarkSaved"/> and
    /// <see cref="Restore"/> set it, and the job never interprets it.
    /// </summary>
    public ConcurrencyToken? ConcurrencyToken { get; private set; }

    /// <summary>The three stages, always in the order Refine, Generate, Caption.</summary>
    public IReadOnlyList<JobStage> Stages { get; }

    /// <summary>
    /// The status changes recorded since the job was created, rebuilt, or last saved, oldest first.
    /// </summary>
    /// <remarks>
    /// This is a live read-only view of the job's own list, not a copy: it shows each later change as soon as it is
    /// recorded, and <see cref="MarkSaved"/> empties it in place. So a caller reads the entries it needs before it calls
    /// <see cref="MarkSaved"/>.
    /// </remarks>
    public IReadOnlyList<JobEvent> PendingEvents { get; }

    /// <summary>
    /// The stage that may start or be skipped now: the first <see cref="StageStatus.Pending"/> stage in sequence order.
    /// Null when the job is terminal, while any stage is running, and when no stage is pending.
    /// </summary>
    public StageType? NextStage
    {
        get
        {
            if (IsTerminal || _stages.Exists(static stage => stage.Status == StageStatus.Running))
            {
                return null;
            }

            return _stages.Find(static stage => stage.Status == StageStatus.Pending)?.Type;
        }
    }

    // Succeeded, Failed, and Cancelled are final: a job in one of them accepts no stage change.
    private bool IsTerminal => Status is JobStatus.Succeeded or JobStatus.Failed or JobStatus.Cancelled;

    /// <summary>Creates a queued job with three pending stages.</summary>
    /// <param name="originalPrompt">The original prompt. Must not be null. Its length and content are not checked.</param>
    /// <param name="seed">The seed for image generation. Must not be negative.</param>
    /// <param name="workflowName">The name of the workflow to run. Must not be null. Whether it names a workflow is not checked.</param>
    /// <param name="createdAt">
    /// When the job was created. Must not be before <see cref="DateTimeOffset.UnixEpoch"/>. Kept at offset zero and in
    /// whole microseconds.
    /// </param>
    /// <returns>A job with status <see cref="JobStatus.Queued"/>, no token, and no pending events.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="originalPrompt"/> or <paramref name="workflowName"/> is null. The exception names the parameter.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="seed"/> is negative, or <paramref name="createdAt"/> is before the Unix epoch. The exception names
    /// the parameter.
    /// </exception>
    public static Job Create(string originalPrompt, long seed, string workflowName, DateTimeOffset createdAt)
    {
        // Only the shape is checked. Limits such as a maximum prompt length belong to request validation, not to the job.
        ArgumentNullException.ThrowIfNull(originalPrompt);
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        ArgumentNullException.ThrowIfNull(workflowName);

        // The id is made from this time, and Guid.CreateVersion7 throws for a time before the Unix epoch. Checking first
        // makes the exception name this method's parameter instead of one the caller never sees.
        ArgumentOutOfRangeException.ThrowIfLessThan(createdAt, DateTimeOffset.UnixEpoch);

        DateTimeOffset created = Normalize(createdAt);
        List<JobStage> stages =
        [
            .. StageOrder.Select(static (type, index) => new JobStage(
                type,
                index + 1,
                StageStatus.Pending,
                attemptCount: 0,
                lastError: null,
                outOfScopeReason: null,
                startedAt: null,
                completedAt: null)),
        ];

        // The domain makes the id from the creation time, so the job has its id before it is stored.
        return new Job(
            Guid.CreateVersion7(created),
            JobStatus.Queued,
            originalPrompt,
            seed,
            workflowName,
            requestedBy: null,
            created,
            completedAt: null,
            concurrencyToken: null,
            stages);
    }

    /// <summary>Rebuilds a stored job from its snapshot.</summary>
    /// <param name="snapshot">The stored values. Its stages may be listed in any order.</param>
    /// <returns>
    /// A job with every value of the snapshot, its times at offset zero and in whole microseconds, its stages in sequence
    /// order, and no pending events.
    /// </returns>
    /// <remarks>
    /// Only the shape is checked. The job status is not compared with the stage statuses, so a snapshot may hold a
    /// combination that the other methods never produce, and the rebuilt job follows every rule from that state. The job
    /// builds its own stages and keeps nothing of the snapshot, so a later change to the snapshot's list does not reach it.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The snapshot has a null original prompt, workflow name, token, stage list, or stage entry; a negative seed or
    /// attempt count; not exactly one stage of each type; or an out-of-scope reason on a stage that is not
    /// <see cref="StageStatus.Failed"/>. The exception names <paramref name="snapshot"/>.
    /// </exception>
    public static Job Restore(JobSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // Shape only: each check rejects a record that no job could have been saved from. Request limits are not checked
        // here, for the same reason as in Create.
        if (snapshot.OriginalPrompt is null)
        {
            throw new ArgumentException("The snapshot has no original prompt.", nameof(snapshot));
        }

        if (snapshot.WorkflowName is null)
        {
            throw new ArgumentException("The snapshot has no workflow name.", nameof(snapshot));
        }

        if (snapshot.Seed < 0)
        {
            throw new ArgumentException("The snapshot has a negative seed.", nameof(snapshot));
        }

        // A stored job always has the token of the save that stored it.
        if (snapshot.ConcurrencyToken is null)
        {
            throw new ArgumentException("The snapshot has no concurrency token.", nameof(snapshot));
        }

        if (snapshot.Stages is null)
        {
            throw new ArgumentException("The snapshot has no stage list.", nameof(snapshot));
        }

        if (snapshot.Stages.Any(static stage => stage is null))
        {
            throw new ArgumentException("The snapshot's stage list holds a null entry.", nameof(snapshot));
        }

        if (snapshot.Stages.Count != StageOrder.Length
            || !StageOrder.All(type => snapshot.Stages.Count(stage => stage.Type == type) == 1))
        {
            throw new ArgumentException("The snapshot must hold exactly one stage of each type.", nameof(snapshot));
        }

        foreach (StageSnapshot stage in snapshot.Stages)
        {
            if (stage.AttemptCount < 0)
            {
                throw new ArgumentException($"The {stage.Type} stage has a negative attempt count.", nameof(snapshot));
            }

            // A reason is written only by a flag, and a flag always fails the stage.
            if (stage.OutOfScopeReason is not null && stage.Status != StageStatus.Failed)
            {
                throw new ArgumentException(
                    $"The {stage.Type} stage has an out-of-scope reason but its status is {stage.Status}, not Failed.",
                    nameof(snapshot));
            }
        }

        List<JobStage> stages =
        [
            .. StageOrder.Select((type, index) => RestoreStage(
                snapshot.Stages.Single(stage => stage.Type == type),
                index + 1)),
        ];

        return new Job(
            snapshot.Id,
            snapshot.Status,
            snapshot.OriginalPrompt,
            snapshot.Seed,
            snapshot.WorkflowName,
            snapshot.RequestedBy,
            Normalize(snapshot.CreatedAt),
            snapshot.CompletedAt is { } completedAt ? Normalize(completedAt) : null,
            snapshot.ConcurrencyToken,
            stages);
    }

    /// <summary>Starts the next attempt of a stage.</summary>
    /// <param name="stage">The stage to start. Must equal <see cref="NextStage"/>.</param>
    /// <param name="at">When the attempt started.</param>
    /// <remarks>
    /// The stage becomes <see cref="StageStatus.Running"/>, its attempt count rises by one, and its start time becomes
    /// <paramref name="at"/>, replacing the start time of an earlier attempt. Its last error is kept. A queued job becomes
    /// <see cref="JobStatus.Running"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="stage"/> is not <see cref="NextStage"/>. That covers every stage of a terminal job and every stage
    /// while one is running.
    /// </exception>
    public void StartStage(StageType stage, DateTimeOffset at)
    {
        if (stage != NextStage)
        {
            throw new InvalidOperationException($"The {stage} stage cannot start now, because it is not the next stage.");
        }

        DateTimeOffset time = Normalize(at);
        JobStage target = StageOf(stage);
        int limit = StageAttemptLimits.For(stage);

        target.BeginAttempt(time);
        MoveStage(
            target,
            StageStatus.Running,
            time,
            string.Create(CultureInfo.InvariantCulture, $"Attempt {target.AttemptCount} of {limit} started."));

        if (Status == JobStatus.Queued)
        {
            MoveJob(JobStatus.Running, time, "Work on the job began.");
        }
    }

    /// <summary>Records that the running attempt of a stage succeeded.</summary>
    /// <param name="stage">The stage that succeeded. Must be <see cref="StageStatus.Running"/>.</param>
    /// <param name="at">When it succeeded.</param>
    /// <remarks>
    /// The stage becomes <see cref="StageStatus.Succeeded"/> and ends at <paramref name="at"/>. When every stage has now
    /// succeeded or been skipped, the job becomes <see cref="JobStatus.Succeeded"/> and ends at the same time.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The job is terminal, or the stage is not running.</exception>
    public void SucceedStage(StageType stage, DateTimeOffset at)
    {
        JobStage target = RunningStage(stage);
        DateTimeOffset time = Normalize(at);

        target.Complete(time);
        MoveStage(target, StageStatus.Succeeded, time, "The stage succeeded.");
        SucceedIfDone(time);
    }

    /// <summary>Records that the running attempt of a stage failed with an error.</summary>
    /// <param name="stage">The stage that failed. Must be <see cref="StageStatus.Running"/>.</param>
    /// <param name="error">What went wrong. Must not be null, empty, or only white space. It is stored unchanged.</param>
    /// <param name="at">When it failed.</param>
    /// <remarks>
    /// The error text replaces the stage's last error, and it never appears in a pending entry. With attempts left, the
    /// stage goes back to <see cref="StageStatus.Pending"/> and keeps its count and start time. With none left, Generate
    /// fails the job, and Refine or Caption is skipped so the job goes on. The count of a rebuilt stage can exceed its
    /// limit, and such a stage has no attempts left either.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="error"/> is empty or only white space.</exception>
    /// <exception cref="InvalidOperationException">The job is terminal, or the stage is not running.</exception>
    public void FailStage(StageType stage, string error, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        JobStage target = RunningStage(stage);
        DateTimeOffset time = Normalize(at);
        int count = target.AttemptCount;
        int limit = StageAttemptLimits.For(stage);

        // The error text goes to LastError only. Messages are fixed texts, so no caller text reaches the pending entries.
        target.RecordError(error);

        if (count < limit)
        {
            MoveStage(
                target,
                StageStatus.Pending,
                time,
                string.Create(CultureInfo.InvariantCulture, $"Attempt {count} of {limit} failed. The stage will run again."));
            return;
        }

        target.Complete(time);

        // Generate is the one required stage, so the job cannot go on without it.
        if (stage == StageType.Generate)
        {
            MoveStage(
                target,
                StageStatus.Failed,
                time,
                string.Create(CultureInfo.InvariantCulture, $"Attempt {count} of {limit} failed. No attempts are left."));
            CompletedAt = time;
            MoveJob(JobStatus.Failed, time, "The Generate stage failed with no attempts left.");
            return;
        }

        // Refine and Caption are optional, so the stage is skipped and the job goes on.
        MoveStage(
            target,
            StageStatus.Skipped,
            time,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Attempt {count} of {limit} failed. No attempts are left, and the stage is optional, so it was skipped."));
        SucceedIfDone(time);
    }

    /// <summary>Records that the request was judged to be outside the content scope while the Refine stage ran.</summary>
    /// <param name="stage">Must be <see cref="StageType.Refine"/>, and it must be running.</param>
    /// <param name="reason">Why the request is out of scope.</param>
    /// <param name="at">When it was flagged.</param>
    /// <remarks>
    /// The stage becomes <see cref="StageStatus.Failed"/> with the reason, and the job becomes
    /// <see cref="JobStatus.Failed"/>, both ending at <paramref name="at"/>. A flag is never retried, whatever the attempt
    /// count, because retrying a judgment until it passes would defeat it. The attempt count and the last error stay as
    /// they are.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="stage"/> is not Refine, the job is terminal, or Refine is not running.
    /// </exception>
    public void FlagStage(StageType stage, OutOfScopeReason reason, DateTimeOffset at)
    {
        if (stage != StageType.Refine)
        {
            throw new InvalidOperationException($"Only the Refine stage can be flagged as out of scope, not the {stage} stage.");
        }

        JobStage target = RunningStage(stage);
        DateTimeOffset time = Normalize(at);

        // Both entries carry only the name of the reason.
        string message = reason.ToString();

        target.RecordReason(reason);
        target.Complete(time);
        MoveStage(target, StageStatus.Failed, time, message);
        CompletedAt = time;
        MoveJob(JobStatus.Failed, time, message);
    }

    /// <summary>Skips an optional stage without starting another attempt.</summary>
    /// <param name="stage">The stage to skip. Must equal <see cref="NextStage"/>, and must not be Generate.</param>
    /// <param name="at">When it was skipped.</param>
    /// <remarks>
    /// The stage becomes <see cref="StageStatus.Skipped"/> and ends at <paramref name="at"/>. Its start time, attempt
    /// count, and last error stay as they are, so a stage that never started has no start time. A queued job becomes
    /// <see cref="JobStatus.Running"/>. When every stage has now succeeded or been skipped, the job becomes
    /// <see cref="JobStatus.Succeeded"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="stage"/> is Generate, or it is not <see cref="NextStage"/>.
    /// </exception>
    public void SkipStage(StageType stage, DateTimeOffset at)
    {
        if (stage == StageType.Generate)
        {
            throw new InvalidOperationException("The Generate stage is required and cannot be skipped.");
        }

        if (stage != NextStage)
        {
            throw new InvalidOperationException($"The {stage} stage cannot be skipped now, because it is not the next stage.");
        }

        DateTimeOffset time = Normalize(at);
        JobStage target = StageOf(stage);

        target.Complete(time);

        // A stage may reach this point after a failed attempt sent it back to Pending, so the message says only that
        // the caller asked for the skip and says nothing about attempts.
        MoveStage(target, StageStatus.Skipped, time, "The stage was skipped on request.");

        if (Status == JobStatus.Queued)
        {
            MoveJob(JobStatus.Running, time, "Work on the job began.");
        }

        SucceedIfDone(time);
    }

    /// <summary>Records that the job was saved: stores the new token and empties <see cref="PendingEvents"/>.</summary>
    /// <param name="token">The token of the save.</param>
    /// <remarks>
    /// <see cref="PendingEvents"/> is a live read-only view, and this method empties it in place. So a caller reads the
    /// entries it needs before it calls this method. Nothing else changes and no entry is added. Entries recorded after
    /// this call are kept as usual.
    /// </remarks>
    public void MarkSaved(ConcurrencyToken token)
    {
        ConcurrencyToken = token;
        _pendingEvents.Clear();
    }

    // Rebuilds one stage from its stored values. The sequence comes from the stage type, and the times go to offset zero
    // and whole microseconds.
    private static JobStage RestoreStage(StageSnapshot stage, int sequence)
    {
        return new JobStage(
            stage.Type,
            sequence,
            stage.Status,
            stage.AttemptCount,
            stage.LastError,
            stage.OutOfScopeReason,
            stage.StartedAt is { } startedAt ? Normalize(startedAt) : null,
            stage.CompletedAt is { } completedAt ? Normalize(completedAt) : null);
    }

    // Brings a time to the form the job keeps: offset zero, in whole microseconds. A stored job keeps its times in whole
    // microseconds, so a job that kept a finer time would not equal its own stored form. The digits below a microsecond
    // are cut, never rounded, so a time is never moved forward.
    private static DateTimeOffset Normalize(DateTimeOffset time)
    {
        long ticks = time.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
    }

    // The stage of a type. Called after the NextStage check, so the type is one of the three and the stage exists.
    private JobStage StageOf(StageType stage)
    {
        return _stages.First(candidate => candidate.Type == stage);
    }

    // The stage of a type, when the job is not terminal and that stage is running. Succeed, fail, and flag need exactly
    // this. A value outside the enum finds no stage, so it is refused as a stage that is not running.
    private JobStage RunningStage(StageType stage)
    {
        if (IsTerminal)
        {
            throw new InvalidOperationException($"The job is {Status}, so none of its stages can change.");
        }

        JobStage? target = _stages.Find(candidate => candidate.Type == stage);
        if (target is null || target.Status != StageStatus.Running)
        {
            throw new InvalidOperationException($"The {stage} stage is not running.");
        }

        return target;
    }

    // The only place a stage's status changes. It records the change, so every stage status change is logged by
    // construction.
    private void MoveStage(JobStage stage, StageStatus to, DateTimeOffset at, string message)
    {
        StageStatus from = stage.Status;
        stage.MoveTo(to);
        _pendingEvents.Add(new StageStatusChanged(stage.Type, from, to, at, message));
    }

    // After the constructor, the only place the job's status changes, for the same reason.
    private void MoveJob(JobStatus to, DateTimeOffset at, string message)
    {
        JobStatus from = Status;
        Status = to;
        _pendingEvents.Add(new JobStatusChanged(from, to, at, message));
    }

    // Ends the job as Succeeded once every stage has succeeded or been skipped. Each caller has already recorded the
    // stage's entry, so the job's entry follows it.
    private void SucceedIfDone(DateTimeOffset at)
    {
        if (_stages.TrueForAll(static stage => stage.Status is StageStatus.Succeeded or StageStatus.Skipped))
        {
            CompletedAt = at;
            MoveJob(JobStatus.Succeeded, at, "Every stage succeeded or was skipped.");
        }
    }
}
