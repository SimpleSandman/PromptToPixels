namespace PromptToPixels.Data.Schema;

/// <summary>
/// Checks the names of schema scripts and reads their numbers. A name is four digits, one or more words that each
/// follow a hyphen, and <c>.sql</c>, such as <c>0002-create-job-tables.sql</c>.
/// </summary>
/// <remarks>
/// <para>
/// The number orders the scripts, so the check is strict: four characters <c>0</c> to <c>9</c>, then one or more
/// groups of a hyphen and one or more characters <c>a</c> to <c>z</c> or <c>0</c> to <c>9</c>, then <c>.sql</c> in
/// lower case. Nothing else is accepted: no upper case, no space, no underscore, no folder, no second dot.
/// </para>
/// <para>
/// The check is written with plain string and character operations and no regular expression, so each step can be read
/// against its rule. Characters are compared by range, so a digit or a letter outside ASCII is refused.
/// </para>
/// </remarks>
public static class SchemaScriptName
{
    // The file extension every name ends with.
    private const string Extension = ".sql";

    // The number of digits at the start of a name.
    private const int DigitCount = 4;

    // The shortest valid name: four digits, a hyphen, one word character, and the extension, as in 0001-a.sql.
    private const int ShortestLength = DigitCount + 2 + 4;

    /// <summary>Tells whether a text has the exact shape of a schema script name.</summary>
    /// <param name="name">The text to check. Null is allowed and is not a name.</param>
    /// <returns>
    /// True exactly when the text is four characters <c>0</c> to <c>9</c>, then one or more groups of a hyphen followed
    /// by one or more characters <c>a</c> to <c>z</c> or <c>0</c> to <c>9</c>, then <c>.sql</c>.
    /// </returns>
    public static bool IsValid(string? name)
    {
        // The length is checked first, so every index read below is inside the text.
        if (name is null || name.Length < ShortestLength)
        {
            return false;
        }

        if (!name.EndsWith(Extension, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < DigitCount; i++)
        {
            if (!IsDigit(name[i]))
            {
                return false;
            }
        }

        // The words between the digits and the extension. The first group starts right after the digits.
        int end = name.Length - Extension.Length;
        if (name[DigitCount] != '-')
        {
            return false;
        }

        for (int i = DigitCount; i < end; i++)
        {
            char c = name[i];
            if (c == '-')
            {
                // A hyphen starts a group, so a word character must follow it: not a second hyphen, and not the
                // extension.
                if (i + 1 >= end || name[i + 1] == '-')
                {
                    return false;
                }
            }
            else if (!IsDigit(c) && c is not (>= 'a' and <= 'z'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the number at the start of a valid schema script name.</summary>
    /// <param name="name">A name for which <see cref="IsValid"/> is true.</param>
    /// <returns>The first four characters read as a decimal number, from 0 to 9999.</returns>
    /// <exception cref="ArgumentException">
    /// <see cref="IsValid"/> is false for the name. The exception names <paramref name="name"/>.
    /// </exception>
    public static int NumberOf(string name)
    {
        if (!IsValid(name))
        {
            throw new ArgumentException(
                "The name is not a schema script name. A schema script name is four digits, one or more groups of a"
                    + " hyphen and lower-case letters or digits, and .sql.",
                nameof(name));
        }

        // Each of the four characters is 0 to 9, so arithmetic on them needs no culture.
        int number = 0;
        for (int i = 0; i < DigitCount; i++)
        {
            number = (number * 10) + (name[i] - '0');
        }

        return number;
    }

    // True for the ten ASCII digits only, so a digit from another script is refused.
    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }
}
