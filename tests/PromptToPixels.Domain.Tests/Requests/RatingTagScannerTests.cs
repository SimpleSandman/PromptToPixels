using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests RatingTagScanner.Find: the argument checks, how the text is cut into pieces, how a piece is reduced, how a
/// word is found, and the order and spelling of the result.
/// </summary>
/// <remarks>
/// Interview angle: a filter tested against the ways around it. Each row is either a form that must still be caught,
/// such as a tag in parentheses, behind a weight, or after a brace, or a near miss that must pass, such as an ordinary
/// sentence, a longer word, or a character that only looks like a separator. Every test compares the whole result
/// list, so a wrong order, a duplicate, or the text's own spelling fails as surely as a missed tag.
/// </remarks>
public class RatingTagScannerTests
{
    // Special characters, built from their numbers so this file stays ASCII.
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char EAcute = (char)0xE9;
    private const char FullwidthComma = (char)0xFF0C;

    // Proves a null text, a null wholeTags, and a null wordsAnywhere each throw ArgumentNullException naming that
    // parameter, so a caller learns which argument was missing.
    [Theory]
    [InlineData("text")]
    [InlineData("wholeTags")]
    [InlineData("wordsAnywhere")]
    public void Find_NullArgument_ThrowsNamingIt(string parameter)
    {
        Assert.Throws<ArgumentNullException>(parameter, () => FindWithNull(parameter));
    }

    // Proves an entry that is null, empty, or one space, in either list, is refused with exactly ArgumentException whose
    // ParamName is that list's parameter. A null entry gives ArgumentException too, not ArgumentNullException, because
    // the problem is the list, not a missing argument.
    [Theory]
    [InlineData("wholeTags", null)]
    [InlineData("wholeTags", "")]
    [InlineData("wholeTags", " ")]
    [InlineData("wordsAnywhere", null)]
    [InlineData("wordsAnywhere", "")]
    [InlineData("wordsAnywhere", " ")]
    public void Find_BlankListEntry_ThrowsArgumentExceptionNamingTheList(string listName, string? entry)
    {
        Assert.Throws<ArgumentException>(listName, () => FindWithEntry(listName, entry));
    }

    // Proves a whole tag between commas is found with its case ignored and white space trimmed, and is returned as the
    // list spells it. An ordinary sentence that uses a tag name as a word, the tag safe, longer words that hold a tag
    // name, an empty text, and pieces that are only white space find nothing.
    [Theory]
    [InlineData("portrait, sensitive, violinist", new[] { "sensitive" })]
    [InlineData("portrait, Explicit", new[] { "explicit" })]
    [InlineData("portrait, NSFW", new[] { "nsfw" })]
    [InlineData("explicit", new[] { "explicit" })]
    [InlineData("portrait,  sensitive  ,violinist", new[] { "sensitive" })]
    [InlineData("a sensitive portrait of a violinist", new string[0])]
    [InlineData("portrait, safe", new string[0])]
    [InlineData("explicitly, insensitive", new string[0])]
    [InlineData("", new string[0])]
    [InlineData(", ,", new string[0])]
    [InlineData("nsfw portrait", new string[0])]
    public void Find_PiecesBetweenCommas_MatchWholeTagsOnly(string text, string[] expected)
    {
        Assert.Equal(expected, Tags(text));
    }

    // Proves each separator besides the comma cuts the text: a line feed, a carriage return, the pair of both, a brace
    // on either side, and a pipe. A tag cut off by any of them is found.
    [Theory]
    [InlineData("LineFeed")]
    [InlineData("CarriageReturn")]
    [InlineData("CarriageReturnLineFeed")]
    [InlineData("BracesAndPipe")]
    [InlineData("Pipe")]
    [InlineData("OpenBrace")]
    [InlineData("CloseBrace")]
    public void Find_OtherSeparators_CutTheText(string caseName)
    {
        string text = caseName switch
        {
            "LineFeed" => "portrait" + LineFeed + "explicit",
            "CarriageReturn" => "portrait" + CarriageReturn + "explicit",
            "CarriageReturnLineFeed" => "portrait" + CarriageReturn + LineFeed + "explicit",
            "BracesAndPipe" => "{portrait|explicit}",
            "Pipe" => "portrait|explicit",
            "OpenBrace" => "portrait{explicit",
            "CloseBrace" => "explicit}portrait",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        string[] expected = ["explicit"];

        Assert.Equal(expected, Tags(text));
    }

    // Proves characters that are not separators do not cut the text: a tab, a space, a semicolon, a period, and the
    // fullwidth comma. The tag stays part of a longer piece, so nothing is found.
    [Theory]
    [InlineData("Tab")]
    [InlineData("Space")]
    [InlineData("Semicolon")]
    [InlineData("Period")]
    [InlineData("FullwidthComma")]
    public void Find_CharactersThatAreNotSeparators_DoNotCut(string caseName)
    {
        string text = caseName switch
        {
            "Tab" => "portrait" + Tab + "explicit",
            "Space" => "portrait explicit",
            "Semicolon" => "portrait; explicit",
            "Period" => "portrait. explicit",
            "FullwidthComma" => "portrait" + FullwidthComma + "explicit",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        string[] expected = [];

        Assert.Equal(expected, Tags(text));
    }

    // Proves parentheses, escaped parentheses, and weights are removed before the compare, in any mix and to any depth,
    // so weight syntax cannot carry a tag past the check. The rows cover a weight inside parentheses, nested
    // parentheses, a bare weight, a group cut by a comma on either side, nested weights, spaces around the tag and the
    // number, escaped parentheses, signed and exponent numbers, a trailing period, two weights in a row, a number with
    // two periods, unbalanced parentheses on either side, and a space after the colon.
    [Theory]
    [InlineData("portrait, (explicit:1.5)")]
    [InlineData("(explicit)")]
    [InlineData("((explicit))")]
    [InlineData("explicit:1.5")]
    [InlineData("(portrait, explicit:1.3)")]
    [InlineData("(explicit, portrait:1.3)")]
    [InlineData("((explicit:1.2):.5)")]
    [InlineData("( explicit : 1.5 )")]
    [InlineData(@"\(explicit\)")]
    [InlineData("(explicit:-1)")]
    [InlineData("(explicit:+2)")]
    [InlineData("(explicit:1e3)")]
    [InlineData("(explicit:1E3)")]
    [InlineData("(explicit:1.)")]
    [InlineData("explicit:1:2")]
    [InlineData("(explicit:1.2.3)")]
    [InlineData("(((explicit")]
    [InlineData("explicit)))")]
    [InlineData("explicit: 1.5")]
    public void Find_ParenthesesAndWeights_AreRemovedBeforeTheCompare(string text)
    {
        string[] expected = ["explicit"];

        Assert.Equal(expected, Tags(text));
    }

    // Proves what is not a weight stays, and what the rules do not remove stays: a colon with nothing after it, a word,
    // a lone period, or a lone e after it, a number before the tag, square brackets, a leading ")" and a trailing "(",
    // a backslash not beside a parenthesis, and parentheses inside the tag. Each piece then differs from the tag, so
    // nothing is found.
    [Theory]
    [InlineData("explicit:")]
    [InlineData("explicit:high")]
    [InlineData("explicit:.")]
    [InlineData("explicit:e")]
    [InlineData("1.5:explicit")]
    [InlineData("[explicit]")]
    [InlineData(")explicit(")]
    [InlineData(@"\explicit")]
    [InlineData("ex(plic)it")]
    [InlineData(@"explicit\")]
    public void Find_TextThatIsNotAWeightOrNotRemoved_DoesNotMatch(string text)
    {
        string[] expected = [];

        Assert.Equal(expected, Tags(text));
    }

    // Proves a word of wordsAnywhere is found at the start, in the middle, and at the end of the text, as the whole
    // text, with its case ignored, and beside an underscore, a hash, parentheses, and hyphens, none of which is a letter
    // or digit. A later occurrence is found when an earlier one sits inside a longer word.
    [Theory]
    [InlineData("nsfw portrait")]
    [InlineData("a portrait, not NSFW please")]
    [InlineData("nsfw")]
    [InlineData("nsfw_art")]
    [InlineData("#nsfw")]
    [InlineData("portrait (nsfw)")]
    [InlineData("nsfwx then nsfw")]
    [InlineData("not-nsfw-at-all")]
    public void Find_WordBesideNonLetterOrDigit_IsFound(string text)
    {
        string[] expected = ["nsfw"];

        Assert.Equal(expected, Words(text));
    }

    // Proves a word of wordsAnywhere is not found inside a longer run of letters or digits: a letter or a digit on
    // either side, an accented letter after it, letters with spaces between them, another word, and an empty text.
    [Theory]
    [InlineData("LetterAfter")]
    [InlineData("LetterBefore")]
    [InlineData("DigitAfter")]
    [InlineData("DigitBefore")]
    [InlineData("SpacedLetters")]
    [InlineData("OtherWord")]
    [InlineData("Empty")]
    [InlineData("AccentedLetterAfter")]
    public void Find_WordInsideLongerRun_IsNotFound(string caseName)
    {
        string text = caseName switch
        {
            "LetterAfter" => "nsfwx",
            "LetterBefore" => "unsfw",
            "DigitAfter" => "nsfw2",
            "DigitBefore" => "2nsfw",
            "SpacedLetters" => "n s f w",
            "OtherWord" => "portrait",
            "Empty" => "",
            "AccentedLetterAfter" => "nsfw" + EAcute,
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        string[] expected = [];

        Assert.Equal(expected, Words(text));
    }

    // Proves the order of the result with both lists in use. Whole tags come in the order of wholeTags, not of the text.
    // A tag found twice appears once. A word already found as a whole tag appears once. A word found only as a word
    // comes after the whole tags. An ordinary sentence and the tag safe still find nothing.
    [Theory]
    [InlineData("portrait, explicit, sensitive", new[] { "sensitive", "explicit" })]
    [InlineData("explicit, portrait, explicit", new[] { "explicit" })]
    [InlineData("portrait, nsfw", new[] { "nsfw" })]
    [InlineData("nsfw portrait, explicit", new[] { "explicit", "nsfw" })]
    [InlineData("a sensitive portrait of a violinist", new string[0])]
    [InlineData("portrait, safe", new string[0])]
    public void Find_BothLists_GiveTagsThenWordsEachOnce(string text, string[] expected)
    {
        Assert.Equal(expected, Both(text));
    }

    // Proves the lists are inputs and the result holds the lists' own entries:
    // - safe is found when the caller passes RatingTags.All.
    // - An upper-case entry is returned as the list spells it.
    // - Two empty lists find nothing.
    // - Any word can be passed as a word.
    // - Words come in the order of wordsAnywhere, not of the text.
    // - A word equal to a found tag, ignoring case, is left out.
    [Theory]
    [InlineData("SafeWithAllTags")]
    [InlineData("UpperCaseTag")]
    [InlineData("EmptyLists")]
    [InlineData("OtherWordAsWord")]
    [InlineData("WordsInListOrder")]
    [InlineData("WordFoundAsTag")]
    public void Find_ListsAsInputs_ReturnTheListsOwnEntries(string caseName)
    {
        (string Text, IReadOnlyList<string> WholeTags, IReadOnlyList<string> Words, string[] Expected) row =
            caseName switch
            {
                "SafeWithAllTags" => ("portrait, safe", RatingTags.All, [], ["safe"]),
                "UpperCaseTag" => ("portrait, explicit", ["EXPLICIT"], [], ["EXPLICIT"]),
                "EmptyLists" => ("nsfw, explicit", [], [], []),
                "OtherWordAsWord" => ("a sensitive portrait", [], ["sensitive"], ["sensitive"]),
                "WordsInListOrder" => ("violinist and portrait", [], ["portrait", "violinist"], ["portrait", "violinist"]),
                "WordFoundAsTag" => ("nsfw", ["NSFW"], ["nsfw"], ["NSFW"]),
                _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
            };

        Assert.Equal(row.Expected, RatingTagScanner.Find(row.Text, row.WholeTags, row.Words));
    }

    // Proves a piece that reduces to nothing, or that is shorter than a step looks at, matches nothing and does not
    // throw. The rows are a lone "(" or ")", an empty pair, a lone backslash, a backslash before either parenthesis, a
    // bare weight, and a weight in parentheses. Each step reads a character only after checking the piece is long
    // enough, so none of these reads past either end.
    [Theory]
    [InlineData("(")]
    [InlineData(")")]
    [InlineData("()")]
    [InlineData(@"\")]
    [InlineData(@"\(")]
    [InlineData(@"\)")]
    [InlineData(":1.5")]
    [InlineData("(:1.5)")]
    public void Find_PieceThatReducesToNothingOrIsShort_MatchesNothing(string text)
    {
        string[] expected = [];

        Assert.Equal(expected, Tags(text));
    }

    // The "Tags" call form: the out-of-scope tags as whole tags, and no words.
    private static IReadOnlyList<string> Tags(string text)
    {
        return RatingTagScanner.Find(text, RatingTags.OutOfScope, []);
    }

    // The "Words" call form: no whole tags, and the tags refused as a word.
    private static IReadOnlyList<string> Words(string text)
    {
        return RatingTagScanner.Find(text, [], RatingTags.RejectedAsWord);
    }

    // The "Both" call form: the lists the validator passes.
    private static IReadOnlyList<string> Both(string text)
    {
        return RatingTagScanner.Find(text, RatingTags.OutOfScope, RatingTags.RejectedAsWord);
    }

    // Calls Find with null for one parameter and valid values for the others. An unknown name throws, so a typo in a row
    // can't pass without testing anything.
    private static IReadOnlyList<string> FindWithNull(string parameter)
    {
        return parameter switch
        {
            "text" => RatingTagScanner.Find(null!, RatingTags.OutOfScope, RatingTags.RejectedAsWord),
            "wholeTags" => RatingTagScanner.Find("portrait", null!, RatingTags.RejectedAsWord),
            "wordsAnywhere" => RatingTagScanner.Find("portrait", RatingTags.OutOfScope, null!),
            _ => throw new ArgumentOutOfRangeException(nameof(parameter), parameter, "Unknown parameter."),
        };
    }

    // Calls Find with the named list holding only the given entry, and a valid other list. An unknown name throws.
    private static IReadOnlyList<string> FindWithEntry(string listName, string? entry)
    {
        IReadOnlyList<string> list = [entry!];
        return listName switch
        {
            "wholeTags" => RatingTagScanner.Find("portrait", list, RatingTags.RejectedAsWord),
            "wordsAnywhere" => RatingTagScanner.Find("portrait", RatingTags.OutOfScope, list),
            _ => throw new ArgumentOutOfRangeException(nameof(listName), listName, "Unknown list."),
        };
    }
}
