using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests RequestValidationFailure equality and the members of the two enums it is made of.
/// </summary>
/// <remarks>
/// Interview angle: a failure as data, not as a sentence. A field and a rule are enough to compare, count, and test
/// failures, and value equality lets a test compare a whole list of them with one assertion. The enum members are
/// pinned by name and order, because a renamed, added, or moved member would change what a caller reads.
/// </remarks>
public class RequestValidationFailureTests
{
    // Proves equality follows both the field and the rule through Equals, == and !=. Two values with the same field and
    // rule are equal and hash alike. Two that differ only in the field, or only in the rule, are not equal.
    [Theory]
    [InlineData(RequestField.Prompt, RequestRule.PromptMissing, RequestField.Prompt, RequestRule.PromptMissing, true)]
    [InlineData(RequestField.Prompt, RequestRule.PromptMissing, RequestField.Seed, RequestRule.PromptMissing, false)]
    [InlineData(RequestField.Prompt, RequestRule.PromptMissing, RequestField.Prompt, RequestRule.PromptTooLong, false)]
    public void Equality_FollowsFieldAndRule(
        RequestField firstField,
        RequestRule firstRule,
        RequestField secondField,
        RequestRule secondRule,
        bool expectedEqual)
    {
        RequestValidationFailure left = new(firstField, firstRule);
        RequestValidationFailure right = new(secondField, secondRule);

        Assert.Equal(expectedEqual, left.Equals(right));
        Assert.Equal(expectedEqual, left == right);
        Assert.Equal(!expectedEqual, left != right);
        if (expectedEqual)
        {
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }

    // Proves the member names of RequestField, and of RequestRule, equal the lists in the design, in order. A member
    // that is added, removed, renamed, or moved fails the comparison.
    [Theory]
    [InlineData(typeof(RequestField))]
    [InlineData(typeof(RequestRule))]
    public void EnumMembers_AreTheListedOnesInOrder(Type enumType)
    {
        Assert.Equal(ExpectedNames(enumType), Enum.GetNames(enumType));
    }

    // The member names each enum is designed to have, in order, written out by hand. An unknown type throws, so a typo
    // in a row can't pass without testing anything.
    private static string[] ExpectedNames(Type enumType)
    {
        if (enumType == typeof(RequestField))
        {
            return ["Prompt", "Seed", "WorkflowName"];
        }

        if (enumType == typeof(RequestRule))
        {
            return
            [
                "PromptMissing",
                "PromptTooLong",
                "PromptHasNullCharacter",
                "PromptHasRatingTag",
                "SeedOutOfRange",
                "WorkflowNameUnknown",
            ];
        }

        throw new ArgumentOutOfRangeException(nameof(enumType), enumType, "Unknown enum.");
    }
}
