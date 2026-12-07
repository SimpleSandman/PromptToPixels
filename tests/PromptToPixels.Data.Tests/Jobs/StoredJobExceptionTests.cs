using PromptToPixels.Data.Jobs;

using Xunit;

namespace PromptToPixels.Data.Tests.Jobs;

/// <summary>
/// Tests StoredJobException: it returns the job id and the inner exception it was built with, and it is a sealed type
/// that derives directly from Exception.
/// </summary>
/// <remarks>
/// Interview angle: telling a broken record from a lost race. Rows that cannot be read as a job are a different
/// problem from a save that lost a race, so they get an exception of their own, with the cause inside. Deriving directly
/// from Exception keeps a handler for argument or state errors from catching it by accident. The one read of the type's
/// shape uses IsSealed and BaseType of this type only.
/// </remarks>
public class StoredJobExceptionTests
{
    // Proves the exception returns the job id it was built with.
    [Fact]
    public void JobId_ReturnsGivenId()
    {
        Guid jobId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a60");

        StoredJobException exception = new(jobId, new InvalidOperationException("inner"));

        Assert.Equal(jobId, exception.JobId);
    }

    // Proves the exception returns the very inner exception it was built with.
    [Fact]
    public void InnerException_ReturnsGivenException()
    {
        ArgumentException inner = new("inner");

        StoredJobException exception = new(Guid.NewGuid(), inner);

        Assert.Same(inner, exception.InnerException);
    }

    // Proves the type is sealed and derives directly from Exception.
    [Fact]
    public void Type_IsSealedAndDerivesFromException()
    {
        Assert.True(typeof(StoredJobException).IsSealed);
        Assert.Equal(typeof(Exception), typeof(StoredJobException).BaseType);
    }
}
