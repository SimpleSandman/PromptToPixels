using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests the four mappings between the Domain enums and their stored texts: every member to its literal text and back,
/// unknown and null texts refused, undefined values refused, and every member of each enum covered.
/// </summary>
/// <remarks>
/// Interview angle: a stored value is a contract, not a member name. The texts are written out in each mapping and
/// written again here as literals, so renaming a member, or changing a text by mistake, fails a test instead of
/// changing what is stored. One test per enum walks every defined member, so a member added later fails until it gets
/// a text. That walk with <c>Enum.GetValues</c> is the one place that lists an enum's members.
/// </remarks>
public class StoredEnumTextTests
{
    // Proves each job status maps to its lower-case stored text, written here as a literal.
    [Theory]
    [InlineData(JobStatus.Queued, "queued")]
    [InlineData(JobStatus.Running, "running")]
    [InlineData(JobStatus.Succeeded, "succeeded")]
    [InlineData(JobStatus.Failed, "failed")]
    [InlineData(JobStatus.Cancelled, "cancelled")]
    public void JobStatusToStored_EachMember_GivesText(JobStatus value, string expected)
    {
        Assert.Equal(expected, JobStatusText.ToStored(value));
    }

    // Proves each stored job status text maps back to its member.
    [Theory]
    [InlineData("queued", JobStatus.Queued)]
    [InlineData("running", JobStatus.Running)]
    [InlineData("succeeded", JobStatus.Succeeded)]
    [InlineData("failed", JobStatus.Failed)]
    [InlineData("cancelled", JobStatus.Cancelled)]
    public void JobStatusFromStored_EachText_GivesMember(string text, JobStatus expected)
    {
        Assert.Equal(expected, JobStatusText.FromStored(text));
    }

    // Proves each stage status maps to its lower-case stored text, written here as a literal.
    [Theory]
    [InlineData(StageStatus.Pending, "pending")]
    [InlineData(StageStatus.Running, "running")]
    [InlineData(StageStatus.Succeeded, "succeeded")]
    [InlineData(StageStatus.Failed, "failed")]
    [InlineData(StageStatus.Skipped, "skipped")]
    public void StageStatusToStored_EachMember_GivesText(StageStatus value, string expected)
    {
        Assert.Equal(expected, StageStatusText.ToStored(value));
    }

    // Proves each stored stage status text maps back to its member.
    [Theory]
    [InlineData("pending", StageStatus.Pending)]
    [InlineData("running", StageStatus.Running)]
    [InlineData("succeeded", StageStatus.Succeeded)]
    [InlineData("failed", StageStatus.Failed)]
    [InlineData("skipped", StageStatus.Skipped)]
    public void StageStatusFromStored_EachText_GivesMember(string text, StageStatus expected)
    {
        Assert.Equal(expected, StageStatusText.FromStored(text));
    }

    // Proves each stage type maps to its lower-case stored text, written here as a literal.
    [Theory]
    [InlineData(StageType.Refine, "refine")]
    [InlineData(StageType.Generate, "generate")]
    [InlineData(StageType.Caption, "caption")]
    public void StageTypeToStored_EachMember_GivesText(StageType value, string expected)
    {
        Assert.Equal(expected, StageTypeText.ToStored(value));
    }

    // Proves each stored stage type text maps back to its member.
    [Theory]
    [InlineData("refine", StageType.Refine)]
    [InlineData("generate", StageType.Generate)]
    [InlineData("caption", StageType.Caption)]
    public void StageTypeFromStored_EachText_GivesMember(string text, StageType expected)
    {
        Assert.Equal(expected, StageTypeText.FromStored(text));
    }

    // Proves each out-of-scope reason maps to its stored text, lower case with an underscore, written as a literal.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating, "content_rating")]
    [InlineData(OutOfScopeReason.RealPerson, "real_person")]
    public void OutOfScopeReasonToStored_EachMember_GivesText(OutOfScopeReason value, string expected)
    {
        Assert.Equal(expected, OutOfScopeReasonText.ToStored(value));
    }

    // Proves each stored reason text maps back to its member.
    [Theory]
    [InlineData("content_rating", OutOfScopeReason.ContentRating)]
    [InlineData("real_person", OutOfScopeReason.RealPerson)]
    public void OutOfScopeReasonFromStored_EachText_GivesMember(string text, OutOfScopeReason expected)
    {
        Assert.Equal(expected, OutOfScopeReasonText.FromStored(text));
    }

    // Proves each mapping compares the whole text, case included, and knows only its own texts: the empty text, a known
    // text with an upper-case first letter, and a text of another mapping are each refused with
    // InvalidOperationException. The texts of another mapping are ones this mapping does not share.
    [Theory]
    [InlineData("JobStatus", "")]
    [InlineData("JobStatus", "Queued")]
    [InlineData("JobStatus", "pending")]
    [InlineData("StageStatus", "")]
    [InlineData("StageStatus", "Pending")]
    [InlineData("StageStatus", "queued")]
    [InlineData("StageType", "")]
    [InlineData("StageType", "Refine")]
    [InlineData("StageType", "queued")]
    [InlineData("OutOfScopeReason", "")]
    [InlineData("OutOfScopeReason", "Content_rating")]
    [InlineData("OutOfScopeReason", "refine")]
    public void FromStored_UnknownText_ThrowsInvalidOperation(string mapping, string text)
    {
        Assert.Throws<InvalidOperationException>(() => FromStored(mapping, text));
    }

    // Proves each mapping refuses a null text with ArgumentNullException naming the parameter text.
    [Theory]
    [InlineData("JobStatus")]
    [InlineData("StageStatus")]
    [InlineData("StageType")]
    [InlineData("OutOfScopeReason")]
    public void FromStored_Null_ThrowsArgumentNull(string mapping)
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => FromStored(mapping, null!));

        Assert.Equal("text", exception.ParamName);
    }

    // Proves each mapping refuses an enum value that no member has, made by a cast from 999, with
    // InvalidOperationException.
    [Theory]
    [InlineData("JobStatus")]
    [InlineData("StageStatus")]
    [InlineData("StageType")]
    [InlineData("OutOfScopeReason")]
    public void ToStored_UndefinedValue_ThrowsInvalidOperation(string mapping)
    {
        Assert.Throws<InvalidOperationException>(() => ToStoredUndefined(mapping));
    }

    // Proves every defined member of each enum has a text and comes back as itself, so a member added later fails here
    // until its mapping gets a text. The list of members must not be empty, so the check cannot pass by finding nothing.
    [Theory]
    [InlineData("JobStatus")]
    [InlineData("StageStatus")]
    [InlineData("StageType")]
    [InlineData("OutOfScopeReason")]
    public void EveryMapping_EachDefinedMember_RoundTrips(string mapping)
    {
        switch (mapping)
        {
            case "JobStatus":
                AssertRoundTrips(Enum.GetValues<JobStatus>(), JobStatusText.ToStored, JobStatusText.FromStored);
                break;
            case "StageStatus":
                AssertRoundTrips(Enum.GetValues<StageStatus>(), StageStatusText.ToStored, StageStatusText.FromStored);
                break;
            case "StageType":
                AssertRoundTrips(Enum.GetValues<StageType>(), StageTypeText.ToStored, StageTypeText.FromStored);
                break;
            case "OutOfScopeReason":
                AssertRoundTrips(
                    Enum.GetValues<OutOfScopeReason>(),
                    OutOfScopeReasonText.ToStored,
                    OutOfScopeReasonText.FromStored);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mapping), mapping, "Unknown mapping.");
        }
    }

    // Calls FromStored of the named mapping. An unknown name throws, so a typo in a row cannot pass.
    private static void FromStored(string mapping, string text)
    {
        switch (mapping)
        {
            case "JobStatus":
                _ = JobStatusText.FromStored(text);
                break;
            case "StageStatus":
                _ = StageStatusText.FromStored(text);
                break;
            case "StageType":
                _ = StageTypeText.FromStored(text);
                break;
            case "OutOfScopeReason":
                _ = OutOfScopeReasonText.FromStored(text);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mapping), mapping, "Unknown mapping.");
        }
    }

    // Calls ToStored of the named mapping with the value 999, which no member of the four enums has. An unknown name
    // throws.
    private static void ToStoredUndefined(string mapping)
    {
        switch (mapping)
        {
            case "JobStatus":
                _ = JobStatusText.ToStored((JobStatus)999);
                break;
            case "StageStatus":
                _ = StageStatusText.ToStored((StageStatus)999);
                break;
            case "StageType":
                _ = StageTypeText.ToStored((StageType)999);
                break;
            case "OutOfScopeReason":
                _ = OutOfScopeReasonText.ToStored((OutOfScopeReason)999);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mapping), mapping, "Unknown mapping.");
        }
    }

    // Asserts that the list is not empty and that each member comes back as itself through its text.
    private static void AssertRoundTrips<TEnum>(TEnum[] members, Func<TEnum, string> toStored, Func<string, TEnum> fromStored)
        where TEnum : struct, Enum
    {
        Assert.NotEmpty(members);
        Assert.All(members, member => Assert.Equal(member, fromStored(toStored(member))));
    }
}
