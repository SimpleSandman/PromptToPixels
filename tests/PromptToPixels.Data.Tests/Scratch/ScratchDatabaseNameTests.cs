using PromptToPixels.Data.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Scratch;

/// <summary>
/// Tests ScratchDatabaseName: the names Create makes, the exact shape IsValid accepts, and the exception EnsureValid
/// throws.
/// </summary>
/// <remarks>
/// Interview angle: an allow-list guard tested from both sides. The name goes into SQL text and is the one thing that
/// stands between test code and the development database, so the check accepts one exact shape and nothing else. The
/// rows that must be refused include the real databases on the server, near misses by one character on either side of
/// the length, the wrong case, padding, and characters that would end an SQL statement or a quoted string.
/// </remarks>
public class ScratchDatabaseNameTests
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;

    // A name of the exact scratch shape.
    private const string ValidName = "p2p_test_0123456789abcdef0123456789abcdef";

    // Proves Create returns a name of 41 characters that starts with the prefix and passes IsValid, so every name it
    // makes can go through the guard.
    [Fact]
    public void Create_Called_ReturnsValidNameWithPrefix()
    {
        string name = ScratchDatabaseName.Create();

        Assert.Equal(41, name.Length);
        Assert.StartsWith("p2p_test_", name, StringComparison.Ordinal);
        Assert.True(ScratchDatabaseName.IsValid(name));
    }

    // Proves two calls of Create return different names, so two scratch databases do not collide.
    [Fact]
    public void Create_TwoCalls_ReturnDifferentNames()
    {
        string first = ScratchDatabaseName.Create();
        string second = ScratchDatabaseName.Create();

        Assert.NotEqual(first, second);
    }

    // Proves the prefix is the literal p2p_test_, which a database left behind by a killed run is recognized by.
    [Fact]
    public void Prefix_Value_IsLiteral()
    {
        Assert.Equal("p2p_test_", ScratchDatabaseName.Prefix);
    }

    // Proves IsValid accepts names of the exact shape: the prefix and 32 lower-case hexadecimal digits, including the
    // highest and the lowest digit throughout.
    [Theory]
    [InlineData("p2p_test_0123456789abcdef0123456789abcdef")]
    [InlineData("p2p_test_ffffffffffffffffffffffffffffffff")]
    [InlineData("p2p_test_00000000000000000000000000000000")]
    public void IsValid_ExactShape_ReturnsTrue(string name)
    {
        Assert.True(ScratchDatabaseName.IsValid(name));
    }

    // Proves IsValid refuses everything else: null, empty, and blank text, the development database's name, the
    // server's own databases, the bare prefix, one digit too few or too many, the prefix or digits in upper case, a
    // letter beyond f, a space before or after a valid name, and a semicolon or an apostrophe as the last character.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("prompttopixels")]
    [InlineData("postgres")]
    [InlineData("template1")]
    [InlineData("p2p_test_")]
    [InlineData("p2p_test_0123456789abcdef0123456789abcde")]
    [InlineData("p2p_test_0123456789abcdef0123456789abcdef0")]
    [InlineData("P2P_TEST_0123456789abcdef0123456789abcdef")]
    [InlineData("p2p_test_0123456789ABCDEF0123456789abcdef")]
    [InlineData("p2p_test_0123456789abcdeg0123456789abcdef")]
    [InlineData(" p2p_test_0123456789abcdef0123456789abcdef")]
    [InlineData("p2p_test_0123456789abcdef0123456789abcdef ")]
    [InlineData("p2p_test_0123456789abcdef0123456789abcde;")]
    [InlineData("p2p_test_0123456789abcdef0123456789abcde'")]
    public void IsValid_OtherText_ReturnsFalse(string? name)
    {
        Assert.False(ScratchDatabaseName.IsValid(name));
    }

    // Proves a valid name followed by a line feed is refused. The length check catches it, so a check that trimmed the
    // name first, or matched only up to a line end, would fail here.
    [Fact]
    public void IsValid_ValidNameWithTrailingLineFeed_ReturnsFalse()
    {
        string name = ValidName + LineFeed;

        Assert.False(ScratchDatabaseName.IsValid(name));
    }

    // Proves EnsureValid refuses the development database's name with exactly ArgumentException naming the parameter
    // name, the type and name the callers' guards rely on.
    [Fact]
    public void EnsureValid_DevelopmentDatabaseName_ThrowsArgumentExceptionNamingName()
    {
        Assert.Throws<ArgumentException>("name", () => ScratchDatabaseName.EnsureValid("prompttopixels"));
    }

    // Proves EnsureValid returns without an exception for a name of the exact shape.
    [Fact]
    public void EnsureValid_ValidName_Returns()
    {
        Exception? exception = Record.Exception(() => ScratchDatabaseName.EnsureValid(ValidName));

        Assert.Null(exception);
    }
}
