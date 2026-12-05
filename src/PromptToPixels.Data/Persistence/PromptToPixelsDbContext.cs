using Microsoft.EntityFrameworkCore;

namespace PromptToPixels.Data.Persistence;

/// <summary>
/// The hand-written half of the generated context <see cref="PromptToPixelsDbContext"/>: configuration that the
/// generated half does not hold.
/// </summary>
/// <remarks>
/// The generated half calls <c>OnModelCreatingPartial</c> as the last statement of <c>OnModelCreating</c>, so what this
/// file configures is added on top of the generated mapping. A new scaffold replaces the generated half and leaves this
/// file as it is.
/// </remarks>
public partial class PromptToPixelsDbContext
{
    // Maps Job.Xmin as the concurrency token of the job row. The release notes of version 7.0 of Npgsql's EF Core
    // provider say that a uint property configured with IsRowVersion() is such a token, mapped to PostgreSQL's xmin
    // system column. The column name, the token flag, and the value generation that the model then reports are pinned
    // by tests. The Fluent API is used, not an attribute, because the scaffold puts every other mapping in the context,
    // so the whole model is configured in one form. JobStage and JobEvent get no token: only the job row carries one.
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Job>().Property(job => job.Xmin).IsRowVersion();
    }
}
