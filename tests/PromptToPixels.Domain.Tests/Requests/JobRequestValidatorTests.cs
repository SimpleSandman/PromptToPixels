using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests JobRequestValidator.Validate: each rule on both sides of its boundary, the allowed list as an input, and
/// every failure of one request reported in one call, in a fixed order.
/// </summary>
/// <remarks>
/// Interview angle: validation that collects instead of throwing. A caller gets every problem of a request at once,
/// as plain field and rule values, and can word them however it presents them. Every test compares the whole failure
/// list, so a row that expects one failure also shows that no other is reported, and the order is pinned as part of
/// the contract.
/// </remarks>
public class JobRequestValidatorTests
{
    // An ordinary request that breaks no rule. Each test changes only the value it is about. The values match the job
    // tests' ordinary request, and are declared here so these tests do not depend on the job test helpers.
    private const string DefaultPrompt = "a lighthouse on a cliff at sunset";
    private const long DefaultSeed = 1_234_567L;
    private const string DefaultWorkflowName = "text-to-image";

    // Special characters, built from their numbers so this file stays ASCII.
    private const char Nul = (char)0;
    private const char Tab = (char)9;
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char EnQuad = (char)0x2000;
    private const char HighSurrogate = (char)0xD83D;
    private const char LowSurrogate = (char)0xDE00;

    // Proves a request whose prompt, seed, and workflow name are all valid has no failure, and the result is an empty
    // list, not null.
    [Fact]
    public void Validate_AllValuesValid_ReturnsEmptyList()
    {
        RequestValidationFailure[] expected = [];

        Assert.Equal(
            expected,
            JobRequestValidator.Validate(DefaultPrompt, DefaultSeed, DefaultWorkflowName, WorkflowNames.All));
    }

    // Proves a request with no seed and no workflow name has no failure. Both are acceptable, and picking a seed or
    // applying the default name is left to the caller.
    [Fact]
    public void Validate_NoSeedAndNoWorkflowName_ReturnsEmptyList()
    {
        RequestValidationFailure[] expected = [];

        Assert.Equal(expected, JobRequestValidator.Validate(DefaultPrompt, null, null, WorkflowNames.All));
    }

    // Proves a prompt that is null, empty, one space, a tab with a carriage return and a line feed, or three en quad
    // spaces is missing, and that a missing prompt reports nothing else.
    [Theory]
    [InlineData("Null")]
    [InlineData("Empty")]
    [InlineData("OneSpace")]
    [InlineData("TabCarriageReturnLineFeed")]
    [InlineData("ThreeEnQuads")]
    public void Validate_BlankPrompt_IsMissing(string caseName)
    {
        string? prompt = caseName switch
        {
            "Null" => null,
            "Empty" => "",
            "OneSpace" => " ",
            "TabCarriageReturnLineFeed" => new string(new[] { Tab, CarriageReturn, LineFeed }),
            "ThreeEnQuads" => new string(EnQuad, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        RequestValidationFailure[] expected = [new(RequestField.Prompt, RequestRule.PromptMissing)];

        Assert.Equal(expected, ValidatePrompt(prompt));
    }

    // Proves a prompt of 3,000 spaces is missing and is not also too long: a missing prompt is reported alone.
    [Fact]
    public void Validate_WhiteSpacePastTheLimit_IsOnlyMissing()
    {
        RequestValidationFailure[] expected = [new(RequestField.Prompt, RequestRule.PromptMissing)];

        Assert.Equal(expected, ValidatePrompt(new string(' ', 3000)));
    }

    // Proves the limit on both sides, counted in Char values. 2,000 letters pass and 2,001 are too long. 1,000 pairs of
    // two Char values each are 2,000 and pass, and one more letter makes them too long.
    [Theory]
    [InlineData("TwoThousandLetters", false)]
    [InlineData("TwoThousandOneLetters", true)]
    [InlineData("ThousandPairs", false)]
    [InlineData("ThousandPairsThenLetter", true)]
    public void Validate_PromptLength_IsCountedInCharValues(string caseName, bool tooLong)
    {
        string pair = new(new[] { HighSurrogate, LowSurrogate });
        string prompt = caseName switch
        {
            "TwoThousandLetters" => new string('a', 2000),
            "TwoThousandOneLetters" => new string('a', 2001),
            "ThousandPairs" => string.Concat(Enumerable.Repeat(pair, 1000)),
            "ThousandPairsThenLetter" => string.Concat(Enumerable.Repeat(pair, 1000)) + "a",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        RequestValidationFailure[] expected = tooLong ? [new(RequestField.Prompt, RequestRule.PromptTooLong)] : [];

        Assert.Equal(expected, ValidatePrompt(prompt));
    }

    // Proves the length is counted before any trimming: 1,999 letters and two spaces are 2,001 characters, too long.
    [Fact]
    public void Validate_TrailingSpacesPastTheLimit_IsTooLong()
    {
        RequestValidationFailure[] expected = [new(RequestField.Prompt, RequestRule.PromptTooLong)];

        Assert.Equal(expected, ValidatePrompt(new string('a', 1999) + "  "));
    }

    // Proves the character with code zero is refused at the start, inside, at the end, and alone. The Char.IsWhiteSpace
    // documentation does not list it, so a prompt of only that character is not missing.
    [Theory]
    [InlineData("NulFirst")]
    [InlineData("NulInside")]
    [InlineData("NulLast")]
    [InlineData("NulAlone")]
    public void Validate_NullCharacterAnywhere_IsRefused(string caseName)
    {
        string prompt = caseName switch
        {
            "NulFirst" => Nul + "portrait",
            "NulInside" => "port" + Nul + "rait",
            "NulLast" => "portrait" + Nul,
            "NulAlone" => new string(Nul, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        RequestValidationFailure[] expected = [new(RequestField.Prompt, RequestRule.PromptHasNullCharacter)];

        Assert.Equal(expected, ValidatePrompt(prompt));
    }

    // Proves the rating tag rule through the validator, with both lists in use. A whole tag, a tag in another case, a
    // tag behind a weight, and the word refused anywhere are each refused. An ordinary sentence that uses a tag name as
    // a word, and the tag safe, pass.
    [Theory]
    [InlineData("a sensitive portrait of a violinist", false)]
    [InlineData("portrait, sensitive, violinist", true)]
    [InlineData("portrait, Explicit", true)]
    [InlineData("portrait, (explicit:1.5)", true)]
    [InlineData("nsfw portrait", true)]
    [InlineData("portrait, safe", false)]
    public void Validate_RatingTag_IsRefusedAndSafeIsAllowed(string prompt, bool hasTag)
    {
        RequestValidationFailure[] expected = hasTag ? [new(RequestField.Prompt, RequestRule.PromptHasRatingTag)] : [];

        Assert.Equal(expected, ValidatePrompt(prompt));
    }

    // Proves the seed range on both sides of zero and at the far ends: -1 and long.MinValue are out of range, while 0
    // and long.MaxValue are valid.
    [Theory]
    [InlineData(-1L, true)]
    [InlineData(long.MinValue, true)]
    [InlineData(0L, false)]
    [InlineData(long.MaxValue, false)]
    public void Validate_Seed_MustNotBeNegative(long seed, bool outOfRange)
    {
        RequestValidationFailure[] expected = outOfRange ? [new(RequestField.Seed, RequestRule.SeedOutOfRange)] : [];

        Assert.Equal(expected, JobRequestValidator.Validate(DefaultPrompt, seed, DefaultWorkflowName, WorkflowNames.All));
    }

    // Proves a workflow name must match exactly: ordinal, case included, and not trimmed. An empty name, one space,
    // another case, a file name, a space on either side, and a name that names no workflow are each unknown.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Text-To-Image")]
    [InlineData("TEXT-TO-IMAGE")]
    [InlineData("text-to-image.json")]
    [InlineData(" text-to-image")]
    [InlineData("text-to-image ")]
    [InlineData("no-such-workflow")]
    public void Validate_WorkflowNameNotExact_IsUnknown(string workflowName)
    {
        RequestValidationFailure[] expected = [new(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown)];

        Assert.Equal(expected, ValidateWorkflowName(workflowName, WorkflowNames.All));
    }

    // Proves the allowed list is an input: with the list alpha and beta, beta is valid and text-to-image, which is not
    // in that list, is unknown.
    [Theory]
    [InlineData("beta", false)]
    [InlineData("text-to-image", true)]
    public void Validate_AllowedList_IsAnInput(string workflowName, bool unknown)
    {
        RequestValidationFailure[] expected =
            unknown ? [new(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown)] : [];

        Assert.Equal(expected, ValidateWorkflowName(workflowName, ["alpha", "beta"]));
    }

    // Proves that with an empty allowed list every name is unknown, and that no name is still valid.
    [Theory]
    [InlineData("text-to-image", true)]
    [InlineData(null, false)]
    public void Validate_EmptyAllowedList_RefusesEveryNameButNoName(string? workflowName, bool unknown)
    {
        RequestValidationFailure[] expected =
            unknown ? [new(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown)] : [];

        Assert.Equal(expected, ValidateWorkflowName(workflowName, []));
    }

    // Proves a null allowed list throws ArgumentNullException naming allowedWorkflowNames. It is the one argument that
    // throws, because it comes from the code, not from the client.
    [Fact]
    public void Validate_NullAllowedList_ThrowsNamingIt()
    {
        Assert.Throws<ArgumentNullException>(
            "allowedWorkflowNames",
            () => JobRequestValidator.Validate(DefaultPrompt, DefaultSeed, DefaultWorkflowName, null!));
    }

    // Proves every check reports in one call, in the stated order, and that the tag scan is skipped for a prompt that is
    // too long. The prompt is a piece that is a tag, a comma, the character with code zero, and 1,991 letters: 2,001
    // characters in all. It is too long and holds the character with code zero, but its tag is not reported. The seed
    // is -1 and the name is unknown.
    [Fact]
    public void Validate_TooLongPromptAndOtherFailures_ReportsAllButTheTagInOrder()
    {
        string prompt = "explicit," + Nul + new string('a', 1991);
        RequestValidationFailure[] expected =
        [
            new(RequestField.Prompt, RequestRule.PromptTooLong),
            new(RequestField.Prompt, RequestRule.PromptHasNullCharacter),
            new(RequestField.Seed, RequestRule.SeedOutOfRange),
            new(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown),
        ];

        Assert.Equal(expected, JobRequestValidator.Validate(prompt, -1L, "nope", WorkflowNames.All));
    }

    // Proves a missing prompt is reported together with the failures of the other two fields, in order.
    [Fact]
    public void Validate_MissingPromptWithOtherFailures_ReportsAllInOrder()
    {
        RequestValidationFailure[] expected =
        [
            new(RequestField.Prompt, RequestRule.PromptMissing),
            new(RequestField.Seed, RequestRule.SeedOutOfRange),
            new(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown),
        ];

        Assert.Equal(expected, JobRequestValidator.Validate(null, -1L, "nope", WorkflowNames.All));
    }

    // Proves that in a prompt within the limit, the character with code zero and a tag are both reported, the character
    // first. The prompt is a piece that is a tag, a comma, the character with code zero, and an ordinary word.
    [Fact]
    public void Validate_NullCharacterAndTagInShortPrompt_ReportsBothInOrder()
    {
        string prompt = "explicit," + Nul + "portrait";
        RequestValidationFailure[] expected =
        [
            new(RequestField.Prompt, RequestRule.PromptHasNullCharacter),
            new(RequestField.Prompt, RequestRule.PromptHasRatingTag),
        ];

        Assert.Equal(expected, ValidatePrompt(prompt));
    }

    // Validates the given prompt with the ordinary seed, workflow name, and allowed list.
    private static IReadOnlyList<RequestValidationFailure> ValidatePrompt(string? prompt)
    {
        return JobRequestValidator.Validate(prompt, DefaultSeed, DefaultWorkflowName, WorkflowNames.All);
    }

    // Validates the given workflow name against the given allowed list, with the ordinary prompt and seed.
    private static IReadOnlyList<RequestValidationFailure> ValidateWorkflowName(
        string? workflowName,
        IReadOnlyList<string> allowedWorkflowNames)
    {
        return JobRequestValidator.Validate(DefaultPrompt, DefaultSeed, workflowName, allowedWorkflowNames);
    }
}
