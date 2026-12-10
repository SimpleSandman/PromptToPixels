using Xunit;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// Tests DatabaseNameGuard, the check that keeps a test host away from any database but the class's scratch database.
/// </summary>
/// <remarks>
/// Interview angle: a safety check gets tests of its own. Every HTTP test rests on this guard, so it is pinned here
/// with no host and no server: equal names pass, and every near miss fails, case included, because a database name is
/// compared exactly.
/// </remarks>
public class DatabaseNameGuardTests
{
    // Proves Matches is true for two equal names, and false for two different names, for names that differ only in
    // case, for a null host name, and for an empty host name.
    [Theory]
    [InlineData("scratch_one", "scratch_one", true)]
    [InlineData("scratch_one", "scratch_two", false)]
    [InlineData("Scratch_One", "scratch_one", false)]
    [InlineData(null, "scratch_one", false)]
    [InlineData("", "scratch_one", false)]
    public void Matches_TwoNames_ReturnsListedResult(string? hostDatabaseName, string scratchDatabaseName, bool expected)
    {
        Assert.Equal(expected, DatabaseNameGuard.Matches(hostDatabaseName, scratchDatabaseName));
    }

    // Proves Ensure throws InvalidOperationException for two different names.
    [Fact]
    public void Ensure_DifferentNames_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseNameGuard.Ensure("prompttopixels", "scratch_one"));
    }

    // Proves Ensure returns for two equal names.
    [Fact]
    public void Ensure_EqualNames_ThrowsNothing()
    {
        Exception? recorded = Record.Exception(() => DatabaseNameGuard.Ensure("scratch_one", "scratch_one"));

        Assert.Null(recorded);
    }
}
