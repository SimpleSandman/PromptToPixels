namespace PromptToPixels.Data.Persistence;

/// <summary>
/// The hand-written half of the generated entity <see cref="Job"/>: the concurrency token of the job row.
/// </summary>
/// <remarks>
/// The scaffold command writes the other half into <c>Persistence/Generated</c> and replaces it on every run, so a
/// member added there would be lost at the next scaffold. A member in this file stays, and the drift test, which
/// compares only that folder with a fresh scaffold, does not read this file.
/// </remarks>
public partial class Job
{
    /// <summary>
    /// The value of the row's <c>xmin</c> column. EF Core reads it from the row after a load, an insert, and an update.
    /// Code sets it only on an entity that a context attaches without loading, to state which row version it expects.
    /// </summary>
    /// <remarks>
    /// <c>xmin</c> is a system column of PostgreSQL, so no schema script declares it. An insert sets it, and an update
    /// in a later transaction changes it, also when no column value changes. The property is named after the column,
    /// so a reader sees which value it holds. The context maps it as the job row's concurrency token in
    /// <c>OnModelCreatingPartial</c>: when EF Core sends an update or a delete of the row, it compares the value it read
    /// with the row's value, and a save whose update matches no row throws <c>DbUpdateConcurrencyException</c>.
    /// </remarks>
    public uint Xmin { get; set; }
}
