namespace PromptToPixels.Domain.Requests;

/// <summary>
/// Says whether a request for a generation job is acceptable, by returning every rule the request breaks.
/// </summary>
/// <remarks>
/// <para>
/// Validation returns a list of failures and does not throw, so that a caller can report every problem of a request
/// at once. A failure is a field and a rule. It holds no sentence and none of the client's text.
/// </para>
/// <para>
/// The validator is separate from <see cref="Jobs.Job.Create"/>, which checks shape only. A limit can change later, and
/// a job stored before the change must still load. PromptToPixels.Api calls the validator before it creates a job.
/// </para>
/// <para>
/// It reads no clock, file, or environment variable, creates no random value, keeps no state, and changes none of its
/// arguments. Every text comparison is ordinal.
/// </para>
/// </remarks>
public static class JobRequestValidator
{
    // The character with code zero, built from its number so the source stays ASCII.
    private const char NullCharacter = (char)0;

    /// <summary>Returns every rule that a request breaks, or an empty list when it breaks none.</summary>
    /// <param name="prompt">
    /// The prompt. It must not be null, empty, or only white space. When it is not, it must be at most
    /// <see cref="JobRequestLimits.MaxPromptLength"/> <see cref="char"/> values long, counted before any trimming. It
    /// must not hold the character with code zero. When it is within the limit, it must not hold a tag of
    /// <see cref="RatingTags.OutOfScope"/> as a whole tag, or a tag of <see cref="RatingTags.RejectedAsWord"/> as a word.
    /// </param>
    /// <param name="seed">The seed, or null for none. A seed below <see cref="JobRequestLimits.MinSeed"/> fails.</param>
    /// <param name="workflowName">
    /// The workflow name, or null for none. Any other value must equal an entry of
    /// <paramref name="allowedWorkflowNames"/> exactly: ordinal, case included, and not trimmed.
    /// </param>
    /// <param name="allowedWorkflowNames">The names a request may give, such as <see cref="WorkflowNames.All"/>.</param>
    /// <returns>
    /// The failures in a fixed order: the prompt's, then the seed's, then the workflow name's. A missing prompt gives
    /// <see cref="RequestRule.PromptMissing"/> alone. Otherwise the prompt's failures come in the order
    /// <see cref="RequestRule.PromptTooLong"/>, <see cref="RequestRule.PromptHasNullCharacter"/>,
    /// <see cref="RequestRule.PromptHasRatingTag"/>. An empty list, never null, when there is no failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="allowedWorkflowNames"/> is null. The exception names the parameter. No value of the other three
    /// parameters throws.
    /// </exception>
    public static IReadOnlyList<RequestValidationFailure> Validate(
        string? prompt,
        long? seed,
        string? workflowName,
        IReadOnlyList<string> allowedWorkflowNames)
    {
        ArgumentNullException.ThrowIfNull(allowedWorkflowNames);

        List<RequestValidationFailure> failures = [];

        if (string.IsNullOrWhiteSpace(prompt))
        {
            // A missing prompt has nothing else to check.
            failures.Add(new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptMissing));
        }
        else
        {
            // The length is that of the prompt as given, not trimmed.
            bool tooLong = prompt.Length > JobRequestLimits.MaxPromptLength;
            if (tooLong)
            {
                failures.Add(new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptTooLong));
            }

            // PostgreSQL's character types cannot store the character with code zero, whatever the database character
            // set. The job repository stores jobs in PostgreSQL, so the character is refused here.
            if (prompt.Contains(NullCharacter, StringComparison.Ordinal))
            {
                failures.Add(new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptHasNullCharacter));
            }

            // Reducing a piece can cost work that grows with the square of its length, so the scan runs only on text
            // whose length the limit already bounds.
            if (!tooLong
                && RatingTagScanner.Find(prompt, RatingTags.OutOfScope, RatingTags.RejectedAsWord).Count > 0)
            {
                failures.Add(new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptHasRatingTag));
            }
        }

        // No seed is valid. MaxSeed is the largest long, so no check against it is written.
        if (seed is long value && value < JobRequestLimits.MinSeed)
        {
            failures.Add(new RequestValidationFailure(RequestField.Seed, RequestRule.SeedOutOfRange));
        }

        // No workflow name is valid.
        if (workflowName is not null && !IsAllowed(workflowName, allowedWorkflowNames))
        {
            failures.Add(new RequestValidationFailure(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown));
        }

        return failures.AsReadOnly();
    }

    // True when the name equals an allowed name exactly: ordinal, case included, and not trimmed. A null entry in the
    // list never matches.
    private static bool IsAllowed(string workflowName, IReadOnlyList<string> allowedWorkflowNames)
    {
        foreach (string allowed in allowedWorkflowNames)
        {
            if (string.Equals(workflowName, allowed, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
