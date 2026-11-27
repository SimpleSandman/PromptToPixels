using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Every public value of a job at one moment, as one value that compares by content: the job's own values, the eight
/// values of each stage, the token, and each pending entry.
/// </summary>
/// <remarks>
/// A test that expects a call to change nothing captures the job before and after the call and compares the two
/// captures with one <c>Assert.Equal</c>. Times are kept as round-trip text, so the comparison covers the offset as well
/// as the instant. The stage and entry lists are kept in a <see cref="ValueList{T}"/>, which compares item by item, so the
/// compiler-made record equality covers every member and no field can be left out of the comparison by hand.
/// </remarks>
internal sealed record JobCapture(
    Guid Id,
    JobStatus Status,
    string OriginalPrompt,
    long Seed,
    string WorkflowName,
    string? RequestedBy,
    string? CreatedAt,
    string? CompletedAt,
    ConcurrencyToken? ConcurrencyToken,
    StageType? NextStage,
    JobCapture.ValueList<JobCapture.StageValues> Stages,
    JobCapture.ValueList<JobCapture.EntryValues> PendingEvents)
{
    /// <summary>An empty entry list, for the capture of a job whose pending entries were emptied.</summary>
    public static ValueList<EntryValues> NoEntries { get; } = new([]);

    /// <summary>Captures every public value of a job.</summary>
    public static JobCapture Of(Job job)
    {
        return new JobCapture(
            job.Id,
            job.Status,
            job.OriginalPrompt,
            job.Seed,
            job.WorkflowName,
            job.RequestedBy,
            JobTestData.RoundTrip(job.CreatedAt),
            JobTestData.RoundTrip(job.CompletedAt),
            job.ConcurrencyToken,
            job.NextStage,
            new ValueList<StageValues>(job.Stages.Select(StageValues.Of)),
            new ValueList<EntryValues>(job.PendingEvents.Select(EntryValues.Of)));
    }

    /// <summary>The eight public values of one stage.</summary>
    internal sealed record StageValues(
        StageType Type,
        int Sequence,
        StageStatus Status,
        int AttemptCount,
        string? LastError,
        OutOfScopeReason? OutOfScopeReason,
        string? StartedAt,
        string? CompletedAt)
    {
        /// <summary>Captures the values of one stage.</summary>
        public static StageValues Of(JobStage stage)
        {
            return new StageValues(
                stage.Type,
                stage.Sequence,
                stage.Status,
                stage.AttemptCount,
                stage.LastError,
                stage.OutOfScopeReason,
                JobTestData.RoundTrip(stage.StartedAt),
                JobTestData.RoundTrip(stage.CompletedAt));
        }
    }

    /// <summary>
    /// One pending entry: its kind, the stage for a stage entry (null for a job entry), the change, its time, and its
    /// message.
    /// </summary>
    internal sealed record EntryValues(
        string Kind,
        StageType? Stage,
        string From,
        string To,
        string? OccurredAt,
        string Message)
    {
        /// <summary>Captures one entry. An entry of an unknown kind throws, so a new kind cannot slip past a capture.</summary>
        public static EntryValues Of(JobEvent entry)
        {
            return entry switch
            {
                StageStatusChanged stage => new EntryValues(
                    nameof(StageStatusChanged),
                    stage.Stage,
                    stage.From.ToString(),
                    stage.To.ToString(),
                    JobTestData.RoundTrip(stage.OccurredAt),
                    stage.Message),
                JobStatusChanged job => new EntryValues(
                    nameof(JobStatusChanged),
                    null,
                    job.From.ToString(),
                    job.To.ToString(),
                    JobTestData.RoundTrip(job.OccurredAt),
                    job.Message),
                _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, "Unknown entry type."),
            };
        }
    }

    /// <summary>
    /// A fixed list that is equal to another exactly when both hold equal items in the same order. A failed assertion
    /// prints its items.
    /// </summary>
    internal sealed class ValueList<T> : IEquatable<ValueList<T>>
    {
        private readonly T[] _items;

        /// <summary>Copies the items, so a later change to the source does not change the list.</summary>
        public ValueList(IEnumerable<T> items)
        {
            _items = [.. items];
        }

        /// <inheritdoc/>
        public bool Equals(ValueList<T>? other)
        {
            return other is not null && _items.SequenceEqual(other._items);
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj)
        {
            return Equals(obj as ValueList<T>);
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            HashCode hash = new();
            foreach (T item in _items)
            {
                hash.Add(item);
            }

            return hash.ToHashCode();
        }

        /// <summary>The items in brackets, so a failed assertion shows what differs instead of a type name.</summary>
        public override string ToString()
        {
            return $"[{string.Join(", ", _items)}]";
        }
    }
}
