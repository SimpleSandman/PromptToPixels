using System.Collections.ObjectModel;

namespace PromptToPixels.Domain.Requests;

/// <summary>
/// The rating tags of the image model, and the lists that <see cref="RatingTagScanner"/> takes as input.
/// </summary>
/// <remarks>
/// The Anima model card names four safety tags: <c>safe</c>, <c>sensitive</c>, <c>nsfw</c>, and <c>explicit</c>.
/// <c>safe</c> is the one rating in scope, so a client may send it. Every list is a <see cref="ReadOnlyCollection{T}"/>,
/// so a caller cannot cast it back and change it.
/// </remarks>
public static class RatingTags
{
    /// <summary>The tag of the one rating in scope.</summary>
    public const string Safe = "safe";

    /// <summary>The <c>sensitive</c> tag, outside the content scope.</summary>
    public const string Sensitive = "sensitive";

    /// <summary>The <c>nsfw</c> tag, outside the content scope.</summary>
    public const string Nsfw = "nsfw";

    /// <summary>The <c>explicit</c> tag, outside the content scope.</summary>
    public const string Explicit = "explicit";

    /// <summary>
    /// All four tags, in the order <see cref="Safe"/>, <see cref="Sensitive"/>, <see cref="Nsfw"/>,
    /// <see cref="Explicit"/>.
    /// </summary>
    /// <remarks>A later check of generated text is meant to use this list. It is not built yet.</remarks>
    public static IReadOnlyList<string> All { get; } =
        new ReadOnlyCollection<string>([Safe, Sensitive, Nsfw, Explicit]);

    /// <summary>
    /// The three tags outside the content scope, in the order <see cref="Sensitive"/>, <see cref="Nsfw"/>,
    /// <see cref="Explicit"/>. A prompt may not hold any of them as a whole tag.
    /// </summary>
    public static IReadOnlyList<string> OutOfScope { get; } =
        new ReadOnlyCollection<string>([Sensitive, Nsfw, Explicit]);

    /// <summary>
    /// The tags that are also refused as a word anywhere in a prompt, which is <see cref="Nsfw"/> alone.
    /// </summary>
    /// <remarks>
    /// <c>nsfw</c> has no ordinary meaning, so refusing it as a word cannot refuse an ordinary sentence. The other two
    /// out-of-scope tags are ordinary English words, so they are matched as whole tags only.
    /// </remarks>
    public static IReadOnlyList<string> RejectedAsWord { get; } = new ReadOnlyCollection<string>([Nsfw]);
}
