using System.Collections.ObjectModel;

namespace PromptToPixels.Domain.Requests;

/// <summary>
/// The names of the workflows a request may ask for, as a fixed list in code.
/// </summary>
/// <remarks>
/// A name is matched exactly, and <see cref="JobRequestValidator"/> takes the list of allowed names as input. Nothing in
/// this project ties a name to a workflow file.
/// </remarks>
public static class WorkflowNames
{
    /// <summary>The name of the workflow that makes an image from a prompt.</summary>
    public const string TextToImage = "text-to-image";

    /// <summary>The name to use when a request gives none. It equals <see cref="TextToImage"/>.</summary>
    public const string Default = TextToImage;

    /// <summary>Every known workflow name, which today is <see cref="TextToImage"/> alone.</summary>
    /// <remarks>
    /// The list is a <see cref="ReadOnlyCollection{T}"/>, so a caller cannot cast it back and change it.
    /// </remarks>
    public static IReadOnlyList<string> All { get; } = new ReadOnlyCollection<string>([TextToImage]);
}
