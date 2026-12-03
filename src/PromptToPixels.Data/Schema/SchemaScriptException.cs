namespace PromptToPixels.Data.Schema;

/// <summary>
/// Thrown when a list of schema scripts breaks a rule, or when a run of them fails. It says which rule, which script, and
/// which scripts the run applied before it stopped.
/// </summary>
/// <remarks>
/// A failure is data here, not a sentence: a caller and a test read <see cref="Rule"/> and the script names, never the
/// message. The message names the rule and the script names, and holds no SQL text and no connection string.
/// </remarks>
public sealed class SchemaScriptException : Exception
{
    /// <summary>Stores the rule, the names, and the inner exception.</summary>
    /// <param name="rule">The rule that was broken.</param>
    /// <param name="scriptName">The script the failure is about.</param>
    /// <param name="relatedScriptName">A second script the rule names, or null when the rule names one script only.</param>
    /// <param name="appliedScriptNames">The scripts the run applied before it stopped, in order. Empty for a check.</param>
    /// <param name="innerException">The error PostgreSQL reported, or null when no statement failed.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="scriptName"/> or <paramref name="appliedScriptNames"/> is null.
    /// </exception>
    public SchemaScriptException(
        SchemaScriptRule rule,
        string scriptName,
        string? relatedScriptName,
        IReadOnlyList<string> appliedScriptNames,
        Exception? innerException)
        : base(BuildMessage(rule, scriptName, relatedScriptName), innerException)
    {
        ArgumentNullException.ThrowIfNull(appliedScriptNames);
        Rule = rule;
        ScriptName = scriptName;
        RelatedScriptName = relatedScriptName;
        AppliedScriptNames = appliedScriptNames;
    }

    /// <summary>The rule that was broken.</summary>
    public SchemaScriptRule Rule { get; }

    /// <summary>The script the failure is about. Each rule's documentation says which script that is.</summary>
    public string ScriptName { get; }

    /// <summary>
    /// The earlier of two scripts with one number, for <see cref="SchemaScriptRule.NumberRepeated"/>, or the first
    /// applied script that sorts after <see cref="ScriptName"/>, for <see cref="SchemaScriptRule.AppliedOutOfOrder"/>.
    /// Null for every other rule.
    /// </summary>
    public string? RelatedScriptName { get; }

    /// <summary>
    /// The scripts the run applied before it stopped, in order. Never null, and empty when a check failed before the
    /// first script ran.
    /// </summary>
    public IReadOnlyList<string> AppliedScriptNames { get; }

    // Builds the message from the rule and the names only. It runs before the base constructor, so the null check of the
    // script name is made here.
    private static string BuildMessage(SchemaScriptRule rule, string scriptName, string? relatedScriptName)
    {
        ArgumentNullException.ThrowIfNull(scriptName);
        string related = relatedScriptName is null ? "" : ", see " + relatedScriptName;
        return "Schema script rule " + rule + " stopped the run at " + scriptName + related + ".";
    }
}
