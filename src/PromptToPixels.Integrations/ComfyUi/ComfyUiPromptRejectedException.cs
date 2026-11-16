namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Thrown when ComfyUI answers POST /prompt with HTTP 400, meaning it refused the workflow and queued nothing.
/// </summary>
/// <remarks>
/// The message holds the error type, the message, and every node error line, so a log entry alone says which node
/// and which input were wrong. <see cref="Rejection"/> keeps the same data in parsed form for code that needs it.
/// </remarks>
public sealed class ComfyUiPromptRejectedException : Exception
{
    /// <summary>Creates the exception from a parsed rejection.</summary>
    /// <param name="rejection">The rejection read from the HTTP 400 body.</param>
    public ComfyUiPromptRejectedException(PromptRejection rejection)
        : base(BuildMessage(rejection))
    {
        Rejection = rejection;
    }

    /// <summary>The parsed rejection the message was built from.</summary>
    public PromptRejection Rejection { get; }

    // One header line, then one line per node error. "\n" is used rather than Environment.NewLine so the message is
    // the same on every OS.
    private static string BuildMessage(PromptRejection rejection)
    {
        string header = $"ComfyUI rejected the prompt ({rejection.ErrorType}): {rejection.Message}";
        return rejection.NodeErrors.Count == 0
            ? header
            : header + "\n" + string.Join("\n", rejection.NodeErrors);
    }
}
