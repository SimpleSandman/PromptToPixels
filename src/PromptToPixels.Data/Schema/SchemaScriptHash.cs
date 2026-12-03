using System.Security.Cryptography;
using System.Text;

namespace PromptToPixels.Data.Schema;

/// <summary>Computes the hash of a schema script's text that the journal stores.</summary>
/// <remarks>
/// <para>
/// An applied script is frozen: the journal keeps this hash, and a later run fails when the text gives another one. Line
/// endings are made the same before hashing, because a working copy on Windows has a carriage return and a line feed at
/// the end of each line and the Linux build has a line feed alone. A byte order mark at the very start is dropped, so an
/// editor that adds one does not count as a change.
/// </para>
/// <para>
/// Nothing else is changed. A space or a line feed at the end, or a byte order mark anywhere but the start, gives a
/// different hash.
/// </para>
/// </remarks>
public static class SchemaScriptHash
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>Returns the SHA-256 of a script's text, after its line endings are made the same.</summary>
    /// <param name="text">The script's text.</param>
    /// <returns>64 characters, each <c>0</c> to <c>9</c> or <c>a</c> to <c>f</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// The steps, in order: a byte order mark as the first character is removed. A carriage return directly followed by
    /// a line feed is removed, so the pair becomes one line feed. Every carriage return left becomes a line feed. The
    /// text is encoded as UTF-8 with no byte order mark, and the hash of those bytes is written in lower-case
    /// hexadecimal.
    /// </remarks>
    public static string Compute(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int start = text.Length > 0 && text[0] == ByteOrderMark ? 1 : 0;
        StringBuilder normalized = new(text.Length);
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c != CarriageReturn)
            {
                normalized.Append(c);
                continue;
            }

            // The length is checked before the next character is read, so a carriage return at the very end reads
            // nothing past the text and becomes a line feed below.
            if (i + 1 < text.Length && text[i + 1] == LineFeed)
            {
                // Dropped: the line feed that follows is appended on the next pass of the loop.
                continue;
            }

            normalized.Append(LineFeed);
        }

        // Encoding.GetBytes writes the characters only, with no byte order mark in front.
        byte[] bytes = Encoding.UTF8.GetBytes(normalized.ToString());
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
