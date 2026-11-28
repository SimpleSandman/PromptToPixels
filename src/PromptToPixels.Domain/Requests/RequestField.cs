namespace PromptToPixels.Domain.Requests;

/// <summary>
/// The value of a request for a generation job that a validation failure is about.
/// </summary>
public enum RequestField
{
    /// <summary>The prompt, the text a client sends with the request.</summary>
    Prompt,

    /// <summary>The seed for image generation.</summary>
    Seed,

    /// <summary>The name of the workflow to run.</summary>
    WorkflowName,
}
