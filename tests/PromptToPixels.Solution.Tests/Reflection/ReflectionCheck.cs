namespace PromptToPixels.Solution.Tests.Reflection;

/// <summary>
/// Finds the lines of a C# source text that use reflection, by the texts such a line holds. It reads a text and never a
/// file, and it uses no reflection itself.
/// </summary>
/// <remarks>
/// <para>
/// A line of code is a hit when it holds one of <see cref="Forms"/>, or a <c>typeof(...)</c> that is directly followed by
/// a dot, which reads a member of the type. A comment line is never a hit, so a comment may name what this class looks
/// for. The search is by text and not by meaning, so it can miss a use: the README of this project lists what it does not
/// see.
/// </para>
/// <para>
/// Every text the check looks for is built from two parts in this file, cut so that no line of code here holds one in one
/// piece. Otherwise the guard would report this file.
/// </para>
/// </remarks>
public static class ReflectionCheck
{
    // The opening of a typeof expression, built from two parts for the reason given above.
    private const string TypeofOpening = "type" + "of(";

    /// <summary>The texts that make a line of code a hit, compared ordinally.</summary>
    /// <remarks>
    /// Some of them end where a longer name can follow, on purpose: the one for <c>GetMethod</c> also finds
    /// <c>GetMethods</c>. The two for fields end with the parenthesis, so that <c>GetFieldValue</c> of a data reader is no
    /// hit. <c>GetProperty</c> and <c>GetProperties</c> are left out, because a JSON element and an EF Core entity type
    /// have members of the same names.
    /// </remarks>
    public static IReadOnlyList<string> Forms { get; } =
    [
        "System." + "Reflection",
        "Activator" + ".",
        ".Assem" + "bly",
        ".Base" + "Type",
        ".IsSea" + "led",
        ".IsAssignable" + "From(",
        ".GetMeth" + "od",
        ".GetConstruc" + "tor",
        ".GetMem" + "ber",
        ".GetInter" + "face",
        ".GetCustom" + "Attribute",
        ".GetExported" + "Types",
        ".GetFi" + "eld(",
        ".GetFi" + "elds(",
    ];

    /// <summary>Returns the numbers of the lines of code that use reflection.</summary>
    /// <param name="text">The source text, cut into lines at every line feed.</param>
    /// <returns>The numbers of the hit lines in the order of the text, counted from 1. A line counts once.</returns>
    public static IReadOnlyList<int> HitLines(string text)
    {
        return SourceText.LineNumbers(text, IsHitLine);
    }

    // True when the line is a line of code and holds a form or a typeof that is followed by a dot.
    private static bool IsHitLine(string line)
    {
        if (SourceText.IsCommentLine(line))
        {
            return false;
        }

        return Forms.Any(form => line.Contains(form, StringComparison.Ordinal)) || ReadsAMemberOfTypeof(line);
    }

    // True when, for any typeof on the line, the character directly after its first closing parenthesis is a dot. Every
    // typeof of the line is looked at, so a harmless one does not hide a later one. One with no closing parenthesis on the
    // line is no hit.
    private static bool ReadsAMemberOfTypeof(string line)
    {
        int opening = line.IndexOf(TypeofOpening, StringComparison.Ordinal);
        while (opening >= 0)
        {
            int closing = line.IndexOf(')', opening);
            if (closing >= 0 && closing + 1 < line.Length && line[closing + 1] == '.')
            {
                return true;
            }

            opening = line.IndexOf(TypeofOpening, opening + TypeofOpening.Length, StringComparison.Ordinal);
        }

        return false;
    }
}
