namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// Why ComfyUI refused a workflow sent to POST /prompt, read from its HTTP 400 response.
/// </summary>
/// <remarks>
/// ComfyUI validates the whole graph before it queues anything, so a rejection means no job exists and nothing
/// will appear in /history.
/// </remarks>
/// <param name="ErrorType">The <c>error.type</c> value, such as "prompt_outputs_failed_validation".</param>
/// <param name="Message">The <c>error.message</c> value.</param>
/// <param name="NodeErrors">
/// One line per error in <c>node_errors</c>, in the order of the response, formatted as
/// <c>{nodeId} ({class_type}): {message}</c> plus <c>: {details}</c> when the details are not empty. Empty when the
/// response names no node.
/// </param>
public sealed record PromptRejection(string ErrorType, string Message, IReadOnlyList<string> NodeErrors);
