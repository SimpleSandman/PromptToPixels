using PromptToPixels.Data.Schema;

using Xunit;

namespace PromptToPixels.Data.Tests.Schema;

/// <summary>Tests the constructor of SchemaScript: what it refuses, and that it checks nothing else.</summary>
/// <remarks>
/// Interview angle: keeping a data type dumb on purpose. The constructor refuses only null, so a test can build a script
/// with a bad name or an empty text and see the list rules refuse it, each rule in one place.
/// </remarks>
public class SchemaScriptTests
{
    // Proves a null name is refused with ArgumentNullException naming it.
    [Fact]
    public void Constructor_NullName_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("name", () => new SchemaScript(null!, "SELECT 1;"));
    }

    // Proves a null text is refused with ArgumentNullException naming it.
    [Fact]
    public void Constructor_NullText_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("text", () => new SchemaScript("0001-a.sql", null!));
    }

    // Proves a name that is not valid and an empty text are both kept as given, so the constructor checks nothing else.
    [Fact]
    public void Constructor_InvalidNameAndEmptyText_KeepsBothValues()
    {
        SchemaScript script = new("not a valid name", "");

        Assert.Equal("not a valid name", script.Name);
        Assert.Equal("", script.Text);
    }
}
