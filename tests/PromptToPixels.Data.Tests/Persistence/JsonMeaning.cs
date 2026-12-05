using System.Text.Json.Nodes;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>Compares two JSON texts by the value they hold, not character by character.</summary>
/// <remarks>
/// A <c>jsonb</c> column keeps neither the white space nor the order of the keys of the text that was written, so a
/// test that reads such a value back cannot compare texts. Both texts are parsed with <see cref="JsonNode"/> and the
/// two nodes are compared with <see cref="JsonNode.DeepEquals"/>. JsonMeaningTests shows what that gives: an object
/// with the same properties in another order is equal, an array in another order is not, and the text <c>null</c>
/// equals only itself.
/// </remarks>
public static class JsonMeaning
{
    /// <summary>Returns whether two JSON texts hold the same value.</summary>
    /// <param name="left">A valid JSON text.</param>
    /// <param name="right">A valid JSON text.</param>
    /// <returns>True when both texts parse to equal values.</returns>
    public static bool AreEqual(string left, string right)
    {
        return JsonNode.DeepEquals(JsonNode.Parse(left), JsonNode.Parse(right));
    }
}
