using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Jobs;

/// <summary>The text the API writes for each value of the four Domain enums, and the two failure kinds.</summary>
/// <remarks>
/// Each method is an explicit switch with the texts written out, so renaming a member of an enum changes no text a
/// client reads. The texts equal the stored texts of PromptToPixels.Data, but this class does not call Data's text
/// classes: the wire and the database are separate contracts, and a test compares the two.
/// </remarks>
public static class JobWireText
{
    /// <summary>The failure kind of a request judged outside the content scope.</summary>
    public const string KindOutOfScope = "out_of_scope";

    /// <summary>The failure kind of any other failure.</summary>
    public const string KindError = "error";

    /// <summary>Returns the wire text of a job status.</summary>
    /// <param name="value">The job status.</param>
    /// <returns><c>queued</c>, <c>running</c>, <c>succeeded</c>, <c>failed</c>, or <c>cancelled</c>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToWire(JobStatus value)
    {
        return value switch
        {
            JobStatus.Queued => "queued",
            JobStatus.Running => "running",
            JobStatus.Succeeded => "succeeded",
            JobStatus.Failed => "failed",
            JobStatus.Cancelled => "cancelled",
            _ => throw new InvalidOperationException("The job status has no wire text."),
        };
    }

    /// <summary>Returns the wire text of a stage status.</summary>
    /// <param name="value">The stage status.</param>
    /// <returns><c>pending</c>, <c>running</c>, <c>succeeded</c>, <c>failed</c>, or <c>skipped</c>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToWire(StageStatus value)
    {
        return value switch
        {
            StageStatus.Pending => "pending",
            StageStatus.Running => "running",
            StageStatus.Succeeded => "succeeded",
            StageStatus.Failed => "failed",
            StageStatus.Skipped => "skipped",
            _ => throw new InvalidOperationException("The stage status has no wire text."),
        };
    }

    /// <summary>Returns the wire text of a stage type.</summary>
    /// <param name="value">The stage type.</param>
    /// <returns><c>refine</c>, <c>generate</c>, or <c>caption</c>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToWire(StageType value)
    {
        return value switch
        {
            StageType.Refine => "refine",
            StageType.Generate => "generate",
            StageType.Caption => "caption",
            _ => throw new InvalidOperationException("The stage type has no wire text."),
        };
    }

    /// <summary>Returns the wire text of an out-of-scope reason.</summary>
    /// <param name="value">The reason.</param>
    /// <returns><c>content_rating</c> or <c>real_person</c>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is not a member of the enum.</exception>
    public static string ToWire(OutOfScopeReason value)
    {
        return value switch
        {
            OutOfScopeReason.ContentRating => "content_rating",
            OutOfScopeReason.RealPerson => "real_person",
            _ => throw new InvalidOperationException("The out-of-scope reason has no wire text."),
        };
    }
}
