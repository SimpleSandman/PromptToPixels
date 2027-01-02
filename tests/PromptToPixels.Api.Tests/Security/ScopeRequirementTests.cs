using PromptToPixels.Api.Security;

using Xunit;

namespace PromptToPixels.Api.Tests.Security;

/// <summary>Tests the constructor of ScopeRequirement: which texts it refuses, and that it keeps a valid one.</summary>
/// <remarks>
/// Interview angle: make a wrong policy impossible to build. A requirement for two scopes in one text would never be met,
/// because a claim value is split at the space, and every caller would get a 403 with no hint why. The constructor refuses
/// the text instead.
/// </remarks>
public class ScopeRequirementTests
{
    // Proves null, an empty text, a blank text, and a text with a space inside are refused.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("jobs.read jobs.write")]
    public void Constructor_InvalidScope_Throws(string? scope)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ScopeRequirement(scope!));
    }

    // Proves a valid scope is accepted and comes back unchanged, so the refusals above are about the text.
    [Fact]
    public void Constructor_ValidScope_KeepsIt()
    {
        ScopeRequirement requirement = new("jobs.read");

        Assert.Equal("jobs.read", requirement.Scope);
    }
}
