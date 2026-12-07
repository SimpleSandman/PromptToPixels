namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// An opaque value that a save gives a job. The job carries it and never interprets it.
/// </summary>
/// <remarks>
/// The token exists for the storage behind <see cref="IJobRepository"/>, which gives the job the token of each save and
/// refuses a save whose token is out of date. <see cref="Job.MarkSaved(ConcurrencyToken)"/> sets it,
/// <see cref="Job.Restore(JobSnapshot)"/> takes it from a snapshot, and no other method changes it. Two tokens are equal
/// exactly when their values are equal. The type declares no operator of its own, so a token cannot be added to or
/// compared in order.
/// </remarks>
/// <param name="Value">The raw value.</param>
public readonly record struct ConcurrencyToken(uint Value);
