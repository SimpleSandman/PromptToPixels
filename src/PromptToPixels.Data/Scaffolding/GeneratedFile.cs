namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// One file of the generated EF Core model: its file name and its text.
/// </summary>
/// <remarks>
/// <para>
/// This is Data's own type for a generated file, so that the public members of Data name no type from EF Core's design
/// package. That package is referenced privately, and a caller of Data does not get it.
/// </para>
/// <para>
/// The name is a bare file name. It is later joined to a folder to make the path the file is written to, so a name that
/// holds a folder separator, or that is <c>.</c> or <c>..</c>, is refused: such a name could point outside that folder.
/// Both <c>/</c> and <c>\</c> are refused on every operating system, so a name that is safe on one system is safe on all.
/// </para>
/// </remarks>
public sealed class GeneratedFile
{
    /// <summary>Stores a file name and its text, after checking the name.</summary>
    /// <param name="name">The bare file name, such as <c>Job.cs</c>.</param>
    /// <param name="text">The file's text, unchanged. An empty text is allowed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, only white space, holds <c>/</c> or <c>\</c>, or is <c>.</c> or <c>..</c>.
    /// </exception>
    public GeneratedFile(string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // A name that is a folder step or holds a separator could reach outside the folder it is joined to.
        if (name.Contains('/', StringComparison.Ordinal)
            || name.Contains('\\', StringComparison.Ordinal)
            || name is "." or "..")
        {
            throw new ArgumentException(
                "A generated file name is a bare file name: it holds no / or \\ and is not . or ..",
                nameof(name));
        }

        ArgumentNullException.ThrowIfNull(text);

        Name = name;
        Text = text;
    }

    /// <summary>The bare file name, as given.</summary>
    public string Name { get; }

    /// <summary>The file's text, as given.</summary>
    public string Text { get; }
}
