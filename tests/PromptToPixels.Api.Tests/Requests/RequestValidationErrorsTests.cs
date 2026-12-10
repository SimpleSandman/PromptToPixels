using PromptToPixels.Api.Requests;
using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Api.Tests.Requests;

/// <summary>
/// Tests RequestValidationErrors: the three keys and six sentences against literals, a walk over every field and rule, a
/// value outside each enum, and ToErrors on lists of failures.
/// </summary>
/// <remarks>
/// Interview angle: the client-facing words of a validation failure are a contract of their own. The Domain validator
/// names a field and a rule; this class turns them into keys and sentences, and these tests pin both as literals, so a
/// change to the wording is a visible decision. ToErrors is tested for the grouping rule: one key per field, sentences
/// in the order the validator gave them.
/// </remarks>
public class RequestValidationErrorsTests
{
    // Proves each request field has its literal key.
    [Theory]
    [InlineData(RequestField.Prompt, "prompt")]
    [InlineData(RequestField.Seed, "seed")]
    [InlineData(RequestField.WorkflowName, "workflowName")]
    public void Key_Field_ReturnsLiteral(RequestField field, string expected)
    {
        Assert.Equal(expected, RequestValidationErrors.Key(field));
    }

    // Proves each request rule has its literal sentence.
    [Theory]
    [InlineData(RequestRule.PromptMissing, "A prompt is required.")]
    [InlineData(RequestRule.PromptTooLong, "The prompt is longer than 2,000 characters.")]
    [InlineData(RequestRule.PromptHasNullCharacter, "The prompt holds a character that cannot be stored.")]
    [InlineData(RequestRule.PromptHasRatingTag, "The prompt holds a rating tag that is outside the content scope.")]
    [InlineData(RequestRule.SeedOutOfRange, "The seed must be between 0 and 9223372036854775807.")]
    [InlineData(RequestRule.WorkflowNameUnknown, "The workflow name is not one of the supported names.")]
    public void Message_Rule_ReturnsLiteral(RequestRule rule, string expected)
    {
        Assert.Equal(expected, RequestValidationErrors.Message(rule));
    }

    // Proves every member of RequestField has a key that is not empty, so a field added later fails here.
    [Fact]
    public void Key_EveryField_HasKey()
    {
        Assert.All(
            Enum.GetValues<RequestField>(),
            static field => Assert.False(string.IsNullOrEmpty(RequestValidationErrors.Key(field))));
    }

    // Proves every member of RequestRule has a sentence that is not empty, so a rule added later fails here.
    [Fact]
    public void Message_EveryRule_HasSentence()
    {
        Assert.All(
            Enum.GetValues<RequestRule>(),
            static rule => Assert.False(string.IsNullOrEmpty(RequestValidationErrors.Message(rule))));
    }

    // Proves a value outside RequestField is refused with InvalidOperationException.
    [Fact]
    public void Key_ValueOutsideEnum_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => RequestValidationErrors.Key((RequestField)999));
    }

    // Proves a value outside RequestRule is refused with InvalidOperationException.
    [Fact]
    public void Message_ValueOutsideEnum_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => RequestValidationErrors.Message((RequestRule)999));
    }

    // Proves an empty list gives an empty dictionary.
    [Fact]
    public void ToErrors_EmptyList_ReturnsEmptyDictionary()
    {
        Assert.Empty(RequestValidationErrors.ToErrors([]));
    }

    // Proves one failure gives one key with its one sentence.
    [Fact]
    public void ToErrors_OneFailure_ReturnsOneKeyWithOneSentence()
    {
        Dictionary<string, string[]> errors = RequestValidationErrors.ToErrors(
            [new RequestValidationFailure(RequestField.Seed, RequestRule.SeedOutOfRange)]);

        KeyValuePair<string, string[]> entry = Assert.Single(errors);
        Assert.Equal("seed", entry.Key);
        Assert.Equal(["The seed must be between 0 and 9223372036854775807."], entry.Value);
    }

    // Proves two failures on two fields give two keys, each with its one sentence.
    [Fact]
    public void ToErrors_TwoFieldsFailing_ReturnsTwoKeys()
    {
        Dictionary<string, string[]> errors = RequestValidationErrors.ToErrors(
        [
            new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptMissing),
            new RequestValidationFailure(RequestField.WorkflowName, RequestRule.WorkflowNameUnknown),
        ]);

        Assert.Equal(2, errors.Count);
        Assert.Equal(["A prompt is required."], errors["prompt"]);
        Assert.Equal(["The workflow name is not one of the supported names."], errors["workflowName"]);
    }

    // Proves two failures on one field give one key with both sentences, in the order given.
    [Fact]
    public void ToErrors_OneFieldFailingTwice_KeepsOrder()
    {
        Dictionary<string, string[]> errors = RequestValidationErrors.ToErrors(
        [
            new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptTooLong),
            new RequestValidationFailure(RequestField.Prompt, RequestRule.PromptHasNullCharacter),
        ]);

        KeyValuePair<string, string[]> entry = Assert.Single(errors);
        Assert.Equal("prompt", entry.Key);
        Assert.Equal(
            ["The prompt is longer than 2,000 characters.", "The prompt holds a character that cannot be stored."],
            entry.Value);
    }

    // Proves a null list is refused with ArgumentNullException naming failures.
    [Fact]
    public void ToErrors_Null_ThrowsArgumentNullException()
    {
        ArgumentNullException exception =
            Assert.Throws<ArgumentNullException>(() => RequestValidationErrors.ToErrors(null!));

        Assert.Equal("failures", exception.ParamName);
    }
}
