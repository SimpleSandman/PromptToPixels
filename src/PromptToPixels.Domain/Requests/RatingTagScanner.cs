namespace PromptToPixels.Domain.Requests;

/// <summary>
/// Finds rating tags in a text, as whole tags between separators and as words anywhere.
/// </summary>
/// <remarks>
/// <para>
/// The Anima model card says that tags and natural language can be mixed in a prompt in any order, and that prompt
/// weighting works, with <c>(chibi:2)</c> as its example. The ComfyUI Community Manual writes a weight as
/// <c>(flowers:1.2)</c>, nests weights as in <c>((flowers:1.2):.5)</c>, writes a literal parenthesis with a backslash
/// before it, and writes a random choice as <c>{red|blue}</c>.
/// </para>
/// <para>
/// A tag is matched as a whole piece of the text, because three of the four tag names are ordinary English words, and
/// matching words would refuse a prompt such as <c>a sensitive portrait of a violinist</c>. Parentheses and weights
/// are removed before the compare, so that weight syntax cannot carry a tag past the check. The removal accepts more
/// forms than any one syntax needs. That is safe, because after the removal the whole piece must still equal a tag, so
/// removing more can only refuse more. Braces and pipes cut the text like commas, for the same reason.
/// </para>
/// <para>
/// The scan finds literal tags only. A rating described in ordinary words passes.
/// </para>
/// <para>
/// The lists are inputs, so the same scan can serve more than one check. It is written with plain string and character
/// operations and no regular expression, so each step can be read against its rule. It reads no clock, file, or
/// environment variable, creates no random value, keeps no state, and changes none of its arguments.
/// </para>
/// </remarks>
public static class RatingTagScanner
{
    /// <summary>Returns the entries of two lists that a text holds.</summary>
    /// <param name="text">The text to scan.</param>
    /// <param name="wholeTags">
    /// Entries found when a whole piece of the text, once reduced, equals one, ignoring case. A piece is the text
    /// between two separators: a comma, a carriage return, a line feed, <c>{</c>, <c>}</c>, or <c>|</c>. It is reduced
    /// by trimming white space and removing outer parentheses, escaped parentheses, and a trailing weight, until a
    /// whole round changes nothing.
    /// </param>
    /// <param name="wordsAnywhere">
    /// Entries found where they occur in the text, ignoring case, with no letter or digit directly before or after.
    /// </param>
    /// <returns>
    /// The entries found, spelled as the lists hold them. First come the entries of <paramref name="wholeTags"/> that
    /// some piece matches, in list order. Then come the entries of <paramref name="wordsAnywhere"/> found as words, in
    /// list order, leaving out any that equals an entry already in the result, ignoring case. An empty list when
    /// nothing is found.
    /// </returns>
    /// <remarks>
    /// The cost of this method can grow with the square of a piece's length, because a round of the reduction removes
    /// at most one weight and every round reads the whole piece. A caller bounds the length of the text it passes.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null. The exception names it.</exception>
    /// <exception cref="ArgumentException">
    /// An entry of <paramref name="wholeTags"/> or <paramref name="wordsAnywhere"/> is null, empty, or only white space.
    /// The exception names that list.
    /// </exception>
    public static IReadOnlyList<string> Find(
        string text,
        IReadOnlyList<string> wholeTags,
        IReadOnlyList<string> wordsAnywhere)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(wholeTags);
        ArgumentNullException.ThrowIfNull(wordsAnywhere);
        ThrowIfBlankEntry(wholeTags, nameof(wholeTags));
        ThrowIfBlankEntry(wordsAnywhere, nameof(wordsAnywhere));

        // The separators belong to no piece, and a text with no separator is one piece.
        string[] pieces = text.Split(',', '\r', '\n', '{', '}', '|');
        for (int i = 0; i < pieces.Length; i++)
        {
            pieces[i] = Reduce(pieces[i]);
        }

        List<string> found = [];
        foreach (string tag in wholeTags)
        {
            if (AnyPieceEquals(pieces, tag))
            {
                found.Add(tag);
            }
        }

        foreach (string word in wordsAnywhere)
        {
            if (!ContainsIgnoringCase(found, word) && HoldsWord(text, word))
            {
                found.Add(word);
            }
        }

        return found.AsReadOnly();
    }

    // Refuses a null, empty, or blank entry with a plain ArgumentException that names the list, not the entry. Such an
    // entry cannot name a tag, so it is a mistake of the caller.
    private static void ThrowIfBlankEntry(IReadOnlyList<string> list, string paramName)
    {
        foreach (string entry in list)
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                throw new ArgumentException("The list holds an entry that is null, empty, or only white space.", paramName);
            }
        }
    }

    // Runs the four reduction steps in order and repeats the round until it changes nothing. Every step only removes
    // characters, so a round that changes the piece makes it shorter, and the loop ends.
    private static string Reduce(string piece)
    {
        while (true)
        {
            string before = piece;
            piece = piece.Trim();
            piece = RemoveLeadingOpens(piece);
            piece = RemoveTrailingCloses(piece);
            piece = RemoveWeight(piece);
            if (string.Equals(piece, before, StringComparison.Ordinal))
            {
                return piece;
            }
        }
    }

    // Removes a leading "(", or a leading backslash directly followed by "(", for as long as the piece starts with one.
    // Each index is read only after a length check, so a short piece such as a lone backslash is left as it is.
    private static string RemoveLeadingOpens(string piece)
    {
        while (true)
        {
            if (piece.Length >= 1 && piece[0] == '(')
            {
                piece = piece[1..];
            }
            else if (piece.Length >= 2 && piece[0] == '\\' && piece[1] == '(')
            {
                piece = piece[2..];
            }
            else
            {
                return piece;
            }
        }
    }

    // Removes a trailing ")", together with a backslash directly before it, for as long as the piece ends with one. The
    // character before the ")" is read only when there is one, so a lone ")" is removed without reading past the start.
    private static string RemoveTrailingCloses(string piece)
    {
        while (piece.Length >= 1 && piece[^1] == ')')
        {
            int end = piece.Length - 1;
            if (end >= 1 && piece[end - 1] == '\\')
            {
                end--;
            }

            piece = piece[..end];
        }

        return piece;
    }

    // Removes a trailing weight: the last colon and everything after it, when the rest is one or more weight characters
    // with at least one digit. The weight characters are the digits 0 to 9, ".", "+", "-", "e", "E", and white space.
    // An empty rest has no digit, so a trailing colon stays.
    private static string RemoveWeight(string piece)
    {
        int colon = piece.LastIndexOf(':');
        if (colon < 0)
        {
            return piece;
        }

        bool hasDigit = false;
        for (int i = colon + 1; i < piece.Length; i++)
        {
            char c = piece[i];
            if (c is >= '0' and <= '9')
            {
                hasDigit = true;
            }
            else if (c is not ('.' or '+' or '-' or 'e' or 'E') && !char.IsWhiteSpace(c))
            {
                return piece;
            }
        }

        return hasDigit ? piece[..colon] : piece;
    }

    // True when some reduced piece equals the tag, ignoring case. An empty piece matches nothing.
    private static bool AnyPieceEquals(string[] pieces, string tag)
    {
        foreach (string piece in pieces)
        {
            if (piece.Length > 0 && string.Equals(piece, tag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // True when the list already holds an entry equal to the value, ignoring case.
    private static bool ContainsIgnoringCase(List<string> list, string value)
    {
        foreach (string entry in list)
        {
            if (string.Equals(entry, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // True when the word occurs in the text, ignoring case, at a place where the character directly before it and the
    // character directly after it are each absent or not a letter or digit. Every start is tried, so a later occurrence
    // is found when an earlier one is not. The last start tried is the last one where the whole word still fits, so
    // each compare covers exactly the word's length inside the text, and a word longer than the text tries no start.
    private static bool HoldsWord(string text, string word)
    {
        for (int start = 0; start <= text.Length - word.Length; start++)
        {
            if (string.Compare(text, start, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0)
            {
                continue;
            }

            int after = start + word.Length;
            bool clearBefore = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool clearAfter = after >= text.Length || !char.IsLetterOrDigit(text[after]);
            if (clearBefore && clearAfter)
            {
                return true;
            }
        }

        return false;
    }
}
