namespace PromptToPixels.Data.Schema;

/// <summary>A schema script: the file name of a numbered <c>.sql</c> file and its text.</summary>
/// <remarks>
/// The constructor refuses null and checks nothing else. The rules for names, texts, and numbers are checked by
/// <see cref="SchemaScriptList.Order"/>, so a test can build a script that breaks one of them and see which rule refuses
/// it.
/// </remarks>
public sealed class SchemaScript
{
    /// <summary>Stores the name and the text as given.</summary>
    /// <param name="name">The script's file name, such as <c>0001-create-schema-journal.sql</c>.</param>
    /// <param name="text">The SQL text of the script.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="text"/> is null.</exception>
    public SchemaScript(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        Name = name;
        Text = text;
    }

    /// <summary>The script's file name. The journal records it, and the runner orders scripts by it.</summary>
    public string Name { get; }

    /// <summary>The SQL text of the script, run as one command.</summary>
    public string Text { get; }
}
