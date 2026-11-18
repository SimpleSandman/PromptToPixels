using PromptToPixels.Harness.Measurements;

using Xunit;

namespace PromptToPixels.Harness.Tests.Measurements;

/// <summary>
/// Tests RunMetadata.NotRecorded, the text a metadata field holds when it was not collected.
/// </summary>
/// <remarks>
/// Interview angle: a sentinel that ends up in files is part of the file format. Scripts that read the run summary may
/// look for this exact text, so it is pinned as a literal.
/// </remarks>
public class RunMetadataTests
{
    // Proves the sentinel is exactly "not recorded": lower case, one space, no punctuation.
    [Fact]
    public void NotRecorded_IsExactText()
    {
        Assert.Equal("not recorded", RunMetadata.NotRecorded);
    }
}
