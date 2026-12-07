using PromptToPixels.Domain.Jobs;

using Xunit;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests JobConcurrencyException: it returns the job id and the inner exception it was built with, and it is a sealed
/// type that derives directly from Exception.
/// </summary>
/// <remarks>
/// Interview angle: a conflict the domain can name. The port reports a lost race with an exception of the domain, not
/// with one of the storage library, so a caller can catch it without knowing how jobs are stored. Deriving directly from
/// Exception keeps it from being caught by a handler meant for another kind of error. The one read of the type's shape
/// uses IsSealed and BaseType of this type only.
/// </remarks>
public class JobConcurrencyExceptionTests
{
    // Proves the exception returns the job id it was built with.
    [Fact]
    public void JobId_ReturnsGivenId()
    {
        Guid jobId = new("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c");

        JobConcurrencyException exception = new(jobId, innerException: null);

        Assert.Equal(jobId, exception.JobId);
    }

    // Proves the exception returns the very inner exception it was built with.
    [Fact]
    public void InnerException_ReturnsGivenException()
    {
        InvalidOperationException inner = new("inner");

        JobConcurrencyException exception = new(Guid.NewGuid(), inner);

        Assert.Same(inner, exception.InnerException);
    }

    // Proves the type is sealed and derives directly from Exception.
    [Fact]
    public void Type_IsSealedAndDerivesFromException()
    {
        Assert.True(typeof(JobConcurrencyException).IsSealed);
        Assert.Equal(typeof(Exception), typeof(JobConcurrencyException).BaseType);
    }
}
