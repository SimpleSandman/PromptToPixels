namespace PromptToPixels.Data.Schema;

/// <summary>Checks a list of schema scripts and puts it in the order the runner applies it.</summary>
/// <remarks>
/// <para>
/// The checks need no database, so they run before the runner opens a connection, and a list that breaks a rule changes
/// nothing anywhere.
/// </para>
/// <para>
/// Numbers start at 1 and have no gap and no repeat. A gap would mean that a script was not embedded, and a repeat
/// would leave the order between two scripts to chance. Names are sorted with an ordinal comparison, so the order does
/// not depend on the culture of the machine.
/// </para>
/// </remarks>
public static class SchemaScriptList
{
    /// <summary>Checks the scripts and returns them sorted by name.</summary>
    /// <param name="scripts">The scripts, in any order. The list is not changed.</param>
    /// <returns>A new list of the same scripts, sorted by name with an ordinal comparison. Empty for an empty list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scripts"/> is null.</exception>
    /// <exception cref="ArgumentException">An entry of <paramref name="scripts"/> is null.</exception>
    /// <exception cref="SchemaScriptException">
    /// A script breaks a rule. Walking the scripts in the order given: <see cref="SchemaScriptRule.NameInvalid"/>, then
    /// <see cref="SchemaScriptRule.TextEmpty"/>, for each script. Then, walking the sorted scripts:
    /// <see cref="SchemaScriptRule.NumberRepeated"/> or <see cref="SchemaScriptRule.NumberMissing"/> at the first
    /// script whose number is not its position, counted from 1.
    /// </exception>
    public static IReadOnlyList<SchemaScript> Order(IReadOnlyList<SchemaScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);

        // A pass of its own, so that an argument error is reported before any rule.
        foreach (SchemaScript script in scripts)
        {
            if (script is null)
            {
                throw new ArgumentException("The list of schema scripts holds a null entry.", nameof(scripts));
            }
        }

        foreach (SchemaScript script in scripts)
        {
            if (!SchemaScriptName.IsValid(script.Name))
            {
                throw Broken(SchemaScriptRule.NameInvalid, script.Name, null);
            }

            if (string.IsNullOrWhiteSpace(script.Text))
            {
                throw Broken(SchemaScriptRule.TextEmpty, script.Name, null);
            }
        }

        // OrderBy is a stable sort and makes a copy, so the caller's list keeps its order.
        SchemaScript[] sorted = scripts.OrderBy(script => script.Name, StringComparer.Ordinal).ToArray();

        for (int i = 0; i < sorted.Length; i++)
        {
            int position = i + 1;
            int number = SchemaScriptName.NumberOf(sorted[i].Name);
            if (number == position)
            {
                continue;
            }

            // A number that equals the one before it is a repeat. Any other mismatch means a number is missing.
            if (i > 0 && number == SchemaScriptName.NumberOf(sorted[i - 1].Name))
            {
                throw Broken(SchemaScriptRule.NumberRepeated, sorted[i].Name, sorted[i - 1].Name);
            }

            throw Broken(SchemaScriptRule.NumberMissing, sorted[i].Name, null);
        }

        return sorted;
    }

    // A failure found by a check: no script has run, and no PostgreSQL error is inside.
    private static SchemaScriptException Broken(SchemaScriptRule rule, string scriptName, string? relatedScriptName)
    {
        return new SchemaScriptException(rule, scriptName, relatedScriptName, [], null);
    }
}
