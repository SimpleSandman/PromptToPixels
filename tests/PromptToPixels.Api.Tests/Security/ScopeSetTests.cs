using PromptToPixels.Api.Security;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>
/// Tests ScopeSet.Contains: a scope is found as a whole entry of any claim value, and nothing that only looks like it
/// counts.
/// </summary>
/// <remarks>
/// Interview angle: authorization by text compare goes wrong at the edges. A search for a part of the text would accept
/// <c>jobs.readx</c>, and a compare that ignores letter case would accept a scope that nobody granted. So the rule is a
/// pure function, and its tests list the near misses beside the matches.
/// </remarks>
public class ScopeSetTests
{
    // Proves the scope is found alone, as the first and as the second of two in one value, in the second of two values, and
    // behind two spaces.
    [Theory]
    [InlineData(new[] { "jobs.read" }, "jobs.read")]
    [InlineData(new[] { "jobs.read jobs.write" }, "jobs.read")]
    [InlineData(new[] { "jobs.read jobs.write" }, "jobs.write")]
    [InlineData(new[] { "jobs.write", "jobs.read" }, "jobs.read")]
    [InlineData(new[] { "jobs.read  jobs.write" }, "jobs.write")]
    public void Contains_ScopePresent_ReturnsTrue(string[] claimValues, string scope)
    {
        Assert.True(ScopeSet.Contains(claimValues, scope));
    }

    // Proves the scope is not found in no values, in an empty value, beside only the other scope, as the start or the end
    // of a longer entry, in upper case, and where a tab and no space stands between two scopes.
    [Theory]
    [InlineData(new string[0], "jobs.read")]
    [InlineData(new[] { "" }, "jobs.read")]
    [InlineData(new[] { "jobs.write" }, "jobs.read")]
    [InlineData(new[] { "jobs.readx" }, "jobs.read")]
    [InlineData(new[] { "xjobs.read" }, "jobs.read")]
    [InlineData(new[] { "JOBS.READ" }, "jobs.read")]
    [InlineData(new[] { "jobs.write\tjobs.read" }, "jobs.read")]
    public void Contains_ScopeAbsent_ReturnsFalse(string[] claimValues, string scope)
    {
        Assert.False(ScopeSet.Contains(claimValues, scope));
    }

    // Proves a null list of values is refused, so a caller's mistake does not read as "no scope".
    [Fact]
    public void Contains_NullValues_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ScopeSet.Contains(null!, "jobs.read"));
    }

    // Proves a null, empty, or blank scope to look for is refused, so a policy without a scope cannot be asked about.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Contains_BlankScope_Throws(string? scope)
    {
        Assert.ThrowsAny<ArgumentException>(() => ScopeSet.Contains(["jobs.read"], scope!));
    }
}
