using System.Collections.ObjectModel;

using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests RatingTags: the four tag names, the content and order of the three lists, and that each list is read-only.
/// </summary>
/// <remarks>
/// Interview angle: one source for the tag names of the content policy. The validator and any later check read the
/// same constants and lists, so a reader sees in one place which tags are refused and which one is allowed. Each list
/// is pinned by content and order, because a list that quietly gained or lost a tag would change what the check
/// refuses.
/// </remarks>
public class RatingTagsTests
{
    // Proves the four constants are the literal names safe, sensitive, nsfw, and explicit.
    [Fact]
    public void Constants_AreTheFourLiteralNames()
    {
        Assert.Equal("safe", RatingTags.Safe);
        Assert.Equal("sensitive", RatingTags.Sensitive);
        Assert.Equal("nsfw", RatingTags.Nsfw);
        Assert.Equal("explicit", RatingTags.Explicit);
    }

    // Proves All holds the four names in order, OutOfScope holds the three names other than safe in order, and
    // RejectedAsWord holds nsfw alone. Each list holds nothing else.
    [Fact]
    public void Lists_HoldTheirEntriesInOrder()
    {
        string[] expectedAll = ["safe", "sensitive", "nsfw", "explicit"];
        string[] expectedOutOfScope = ["sensitive", "nsfw", "explicit"];
        string[] expectedRejectedAsWord = ["nsfw"];

        Assert.Equal(expectedAll, RatingTags.All);
        Assert.Equal(expectedOutOfScope, RatingTags.OutOfScope);
        Assert.Equal(expectedRejectedAsWord, RatingTags.RejectedAsWord);
    }

    // Proves each of the three lists is a ReadOnlyCollection, so a caller cannot cast it back and change it.
    [Theory]
    [InlineData("All")]
    [InlineData("OutOfScope")]
    [InlineData("RejectedAsWord")]
    public void List_IsReadOnlyCollection(string listName)
    {
        IReadOnlyList<string> list = listName switch
        {
            "All" => RatingTags.All,
            "OutOfScope" => RatingTags.OutOfScope,
            "RejectedAsWord" => RatingTags.RejectedAsWord,
            _ => throw new ArgumentOutOfRangeException(nameof(listName), listName, "Unknown list."),
        };

        Assert.IsType<ReadOnlyCollection<string>>(list);
    }
}
