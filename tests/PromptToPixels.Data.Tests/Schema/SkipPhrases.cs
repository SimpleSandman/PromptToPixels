using System.Text;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Finds the two phrases that would let a schema script skip an object: IF NOT EXISTS and IF EXISTS.</summary>
/// <remarks>
/// The check is deliberately simple. It also finds a phrase inside a comment, and it cannot catch every way to skip.
/// A schema script never skips, so that a statement fails when the database is not in the state the script expects.
/// </remarks>
public static class SkipPhrases
{
    // The phrases, in the order they are reported.
    private const string IfNotExists = "IF NOT EXISTS";
    private const string IfExists = "IF EXISTS";

    /// <summary>Returns the skip phrases a text holds.</summary>
    /// <param name="text">The text to search.</param>
    /// <returns>
    /// <c>IF NOT EXISTS</c> and then <c>IF EXISTS</c>, each when the text holds it after it is upper-cased with the
    /// invariant culture and every run of white space is replaced by one space. The search is ordinal.
    /// </returns>
    public static IReadOnlyList<string> Find(string text)
    {
        string upper = text.ToUpperInvariant();
        StringBuilder collapsed = new(upper.Length);
        bool inWhiteSpace = false;
        foreach (char c in upper)
        {
            if (char.IsWhiteSpace(c))
            {
                // Only the first character of a run becomes a space, so the run counts as one.
                if (!inWhiteSpace)
                {
                    collapsed.Append(' ');
                }

                inWhiteSpace = true;
            }
            else
            {
                collapsed.Append(c);
                inWhiteSpace = false;
            }
        }

        string searched = collapsed.ToString();
        List<string> found = [];
        if (searched.Contains(IfNotExists, StringComparison.Ordinal))
        {
            found.Add(IfNotExists);
        }

        if (searched.Contains(IfExists, StringComparison.Ordinal))
        {
            found.Add(IfExists);
        }

        return found;
    }
}
