using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests JsonMeaning, the helper that compares two JSON texts by value: equal and different pairs, and the text null.
/// </summary>
/// <remarks>
/// Interview angle: a comparison helper needs tests in both directions. The jsonb tests rely on this helper to call a
/// read-back text equal to what was written. A helper that returned true for everything would let them all pass, so
/// these tests show it also returns false: for a changed value, for an array in another order, and for JSON null
/// against an empty object. No database is needed.
/// </remarks>
public class JsonMeaningTests
{
    // Proves AreEqual on literal pairs: the same text is equal, an object with its keys in another order and other white
    // space is equal, an object with another value is not, and an array in another order is not.
    [Theory]
    [InlineData("""{"a":1,"b":[1,2]}""", """{"a":1,"b":[1,2]}""", true)]
    [InlineData("""{"a":1,"b":[1,2]}""", """{ "b" : [1, 2], "a" : 1 }""", true)]
    [InlineData("""{"a":1}""", """{"a":2}""", false)]
    [InlineData("[1,2]", "[2,1]", false)]
    public void AreEqual_LiteralPairs_ComparesByMeaning(string left, string right, bool expected)
    {
        Assert.Equal(expected, JsonMeaning.AreEqual(left, right));
    }

    // Proves the text null equals the text null, and does not equal an empty object.
    [Fact]
    public void AreEqual_JsonNull_EqualsOnlyJsonNull()
    {
        Assert.True(JsonMeaning.AreEqual("null", "null"));
        Assert.False(JsonMeaning.AreEqual("null", "{}"));
    }
}
