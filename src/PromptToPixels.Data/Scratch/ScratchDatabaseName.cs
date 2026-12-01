namespace PromptToPixels.Data.Scratch;

/// <summary>
/// Makes and checks the names of scratch databases: a fixed prefix followed by 32 lower-case hexadecimal digits.
/// </summary>
/// <remarks>
/// <para>
/// A scratch database name goes into the SQL text of <c>CREATE DATABASE</c> and <c>DROP DATABASE</c>, so every name is
/// checked against this exact shape before it is used. The shape allows only lower-case letters, digits, and
/// underscores, so no quote, semicolon, space, or line break can reach the SQL.
/// </para>
/// <para>
/// The same check is the guard that keeps every other database safe from code that drops scratch databases. The
/// development database's name, and the server's own databases, do not have this shape, so they can never be dropped
/// through <see cref="ScratchDatabase"/>.
/// </para>
/// <para>
/// The check is written with plain string and character operations and no regular expression, so each step can be read
/// against its rule. Every compare is ordinal.
/// </para>
/// </remarks>
public static class ScratchDatabaseName
{
    /// <summary>The text every scratch database name starts with.</summary>
    public const string Prefix = "p2p_test_";

    // The number of hexadecimal digits after the prefix: the length of a GUID written with the "N" format.
    private const int HexDigitCount = 32;

    /// <summary>Returns a new scratch database name: <see cref="Prefix"/> followed by a new GUID in the "N" format.</summary>
    /// <returns>A name of 41 characters for which <see cref="IsValid"/> is true.</returns>
    public static string Create()
    {
        return Prefix + Guid.NewGuid().ToString("N");
    }

    /// <summary>Tells whether a text has the exact shape of a scratch database name.</summary>
    /// <param name="name">The text to check. Null is allowed and is not a name.</param>
    /// <returns>
    /// True exactly when the text is not null, is 41 characters long, starts with <see cref="Prefix"/> by an ordinal
    /// comparison, and each of its last 32 characters is one of <c>0</c> to <c>9</c> or <c>a</c> to <c>f</c>.
    /// </returns>
    public static bool IsValid(string? name)
    {
        // The length is checked before the prefix and the digits, so every index read below is inside the text.
        if (name is null || name.Length != Prefix.Length + HexDigitCount)
        {
            return false;
        }

        if (!name.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        // Only lower-case hexadecimal digits are accepted, because that is what the "N" format writes, and a name of
        // any other spelling was not made by Create.
        for (int i = Prefix.Length; i < name.Length; i++)
        {
            char c = name[i];
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns when a text has the exact shape of a scratch database name, and throws otherwise.</summary>
    /// <param name="name">The text to check.</param>
    /// <exception cref="ArgumentException">
    /// <see cref="IsValid"/> is false for the text. The exception names <paramref name="name"/>. Its message describes
    /// the required shape and does not repeat the refused text.
    /// </exception>
    public static void EnsureValid(string? name)
    {
        if (!IsValid(name))
        {
            throw new ArgumentException(
                "The name is not a scratch database name. A scratch database name is " + Prefix
                    + " followed by 32 lower-case hexadecimal digits.",
                nameof(name));
        }
    }
}
