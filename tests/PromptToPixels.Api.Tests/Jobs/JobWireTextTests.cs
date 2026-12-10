using PromptToPixels.Api.Jobs;
using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Api.Tests.Jobs;

/// <summary>
/// Tests JobWireText: each member of the four enums against its literal text, each text beside Data's stored text, a
/// walk over every member, a value outside each enum, and the two failure kinds.
/// </summary>
/// <remarks>
/// Interview angle: two contracts that must agree without sharing code. The wire texts and the stored texts are written
/// out in two places on purpose, so the database and the API can change apart. These tests pin each wire text as a
/// literal, compare it with the stored text member by member, and walk every member of each enum, so a member added
/// later fails here until it gets a text.
/// </remarks>
public class JobWireTextTests
{
    // Proves each job status has its literal wire text.
    [Theory]
    [InlineData(JobStatus.Queued, "queued")]
    [InlineData(JobStatus.Running, "running")]
    [InlineData(JobStatus.Succeeded, "succeeded")]
    [InlineData(JobStatus.Failed, "failed")]
    [InlineData(JobStatus.Cancelled, "cancelled")]
    public void ToWire_JobStatus_ReturnsLiteral(JobStatus value, string expected)
    {
        Assert.Equal(expected, JobWireText.ToWire(value));
    }

    // Proves each stage status has its literal wire text.
    [Theory]
    [InlineData(StageStatus.Pending, "pending")]
    [InlineData(StageStatus.Running, "running")]
    [InlineData(StageStatus.Succeeded, "succeeded")]
    [InlineData(StageStatus.Failed, "failed")]
    [InlineData(StageStatus.Skipped, "skipped")]
    public void ToWire_StageStatus_ReturnsLiteral(StageStatus value, string expected)
    {
        Assert.Equal(expected, JobWireText.ToWire(value));
    }

    // Proves each stage type has its literal wire text.
    [Theory]
    [InlineData(StageType.Refine, "refine")]
    [InlineData(StageType.Generate, "generate")]
    [InlineData(StageType.Caption, "caption")]
    public void ToWire_StageType_ReturnsLiteral(StageType value, string expected)
    {
        Assert.Equal(expected, JobWireText.ToWire(value));
    }

    // Proves each out-of-scope reason has its literal wire text.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating, "content_rating")]
    [InlineData(OutOfScopeReason.RealPerson, "real_person")]
    public void ToWire_OutOfScopeReason_ReturnsLiteral(OutOfScopeReason value, string expected)
    {
        Assert.Equal(expected, JobWireText.ToWire(value));
    }

    // Proves each job status's wire text equals Data's stored text.
    [Theory]
    [InlineData(JobStatus.Queued)]
    [InlineData(JobStatus.Running)]
    [InlineData(JobStatus.Succeeded)]
    [InlineData(JobStatus.Failed)]
    [InlineData(JobStatus.Cancelled)]
    public void ToWire_JobStatus_EqualsStoredText(JobStatus value)
    {
        Assert.Equal(JobStatusText.ToStored(value), JobWireText.ToWire(value));
    }

    // Proves each stage status's wire text equals Data's stored text.
    [Theory]
    [InlineData(StageStatus.Pending)]
    [InlineData(StageStatus.Running)]
    [InlineData(StageStatus.Succeeded)]
    [InlineData(StageStatus.Failed)]
    [InlineData(StageStatus.Skipped)]
    public void ToWire_StageStatus_EqualsStoredText(StageStatus value)
    {
        Assert.Equal(StageStatusText.ToStored(value), JobWireText.ToWire(value));
    }

    // Proves each stage type's wire text equals Data's stored text.
    [Theory]
    [InlineData(StageType.Refine)]
    [InlineData(StageType.Generate)]
    [InlineData(StageType.Caption)]
    public void ToWire_StageType_EqualsStoredText(StageType value)
    {
        Assert.Equal(StageTypeText.ToStored(value), JobWireText.ToWire(value));
    }

    // Proves each out-of-scope reason's wire text equals Data's stored text.
    [Theory]
    [InlineData(OutOfScopeReason.ContentRating)]
    [InlineData(OutOfScopeReason.RealPerson)]
    public void ToWire_OutOfScopeReason_EqualsStoredText(OutOfScopeReason value)
    {
        Assert.Equal(OutOfScopeReasonText.ToStored(value), JobWireText.ToWire(value));
    }

    // Proves every member of JobStatus has a wire text that is not empty, so a member added later fails here.
    [Fact]
    public void ToWire_EveryJobStatus_HasText()
    {
        Assert.All(Enum.GetValues<JobStatus>(), static value => Assert.False(string.IsNullOrEmpty(JobWireText.ToWire(value))));
    }

    // Proves every member of StageStatus has a wire text that is not empty.
    [Fact]
    public void ToWire_EveryStageStatus_HasText()
    {
        Assert.All(Enum.GetValues<StageStatus>(), static value => Assert.False(string.IsNullOrEmpty(JobWireText.ToWire(value))));
    }

    // Proves every member of StageType has a wire text that is not empty.
    [Fact]
    public void ToWire_EveryStageType_HasText()
    {
        Assert.All(Enum.GetValues<StageType>(), static value => Assert.False(string.IsNullOrEmpty(JobWireText.ToWire(value))));
    }

    // Proves every member of OutOfScopeReason has a wire text that is not empty.
    [Fact]
    public void ToWire_EveryOutOfScopeReason_HasText()
    {
        Assert.All(
            Enum.GetValues<OutOfScopeReason>(),
            static value => Assert.False(string.IsNullOrEmpty(JobWireText.ToWire(value))));
    }

    // Proves a value outside JobStatus is refused with InvalidOperationException.
    [Fact]
    public void ToWire_ValueOutsideJobStatus_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => JobWireText.ToWire((JobStatus)999));
    }

    // Proves a value outside StageStatus is refused with InvalidOperationException.
    [Fact]
    public void ToWire_ValueOutsideStageStatus_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => JobWireText.ToWire((StageStatus)999));
    }

    // Proves a value outside StageType is refused with InvalidOperationException.
    [Fact]
    public void ToWire_ValueOutsideStageType_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => JobWireText.ToWire((StageType)999));
    }

    // Proves a value outside OutOfScopeReason is refused with InvalidOperationException.
    [Fact]
    public void ToWire_ValueOutsideOutOfScopeReason_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => JobWireText.ToWire((OutOfScopeReason)999));
    }

    // Proves the failure kind of an out-of-scope request is out_of_scope.
    [Fact]
    public void KindOutOfScope_IsLiteral()
    {
        Assert.Equal("out_of_scope", JobWireText.KindOutOfScope);
    }

    // Proves the failure kind of any other failure is error.
    [Fact]
    public void KindError_IsLiteral()
    {
        Assert.Equal("error", JobWireText.KindError);
    }
}
