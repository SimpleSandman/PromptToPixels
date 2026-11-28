using System.Collections.ObjectModel;

using PromptToPixels.Domain.Requests;

using Xunit;

namespace PromptToPixels.Domain.Tests.Requests;

/// <summary>
/// Tests WorkflowNames: the one known name, the default that equals it, and the read-only list that holds it.
/// </summary>
/// <remarks>
/// Interview angle: an allow list in code. A fixed list of names, matched exactly, means a request can only ask for a
/// workflow the code knows about. The list is a read-only collection, so no caller can add a name to it at run time.
/// </remarks>
public class WorkflowNamesTests
{
    // Proves TextToImage is the literal text-to-image, Default is that same text, and All holds that one entry and
    // nothing else.
    [Fact]
    public void TextToImage_IsTheDefaultAndTheOnlyEntry()
    {
        string[] expectedAll = ["text-to-image"];

        Assert.Equal("text-to-image", WorkflowNames.TextToImage);
        Assert.Equal("text-to-image", WorkflowNames.Default);
        Assert.Equal(expectedAll, WorkflowNames.All);
    }

    // Proves All is a ReadOnlyCollection, so a caller cannot cast it back and change it.
    [Fact]
    public void All_IsReadOnlyCollection()
    {
        Assert.IsType<ReadOnlyCollection<string>>(WorkflowNames.All);
    }
}
