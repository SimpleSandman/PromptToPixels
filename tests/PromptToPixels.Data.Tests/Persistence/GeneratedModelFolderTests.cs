using System.Text;

using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests GeneratedModelFolder.Read against the real file system: a missing folder, the order and texts of the files, a
/// subfolder left out, and a file with a byte order mark.
/// </summary>
/// <remarks>
/// Interview angle: reading the committed side of a comparison. The drift test reads the generated folder with this
/// helper, so a missing folder must read as no files, not as an error, and a byte order mark that an editor added must
/// not count as a change. All files go into a folder under the test output folder, named with a new GUID, which is
/// removed in Dispose.
/// </remarks>
public sealed class GeneratedModelFolderTests : IDisposable
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;

    // This instance's folder under the test output folder. Made in the constructor, removed with everything in it in
    // Dispose.
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "generated-model-folder-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates this instance's folder.</summary>
    public GeneratedModelFolderTests()
    {
        Directory.CreateDirectory(_root);
    }

    /// <summary>Removes this instance's folder and every file in it.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // Proves a folder that does not exist reads as an empty list.
    [Fact]
    public void Read_MissingDirectory_ReturnsEmpty()
    {
        Assert.Empty(GeneratedModelFolder.Read(Path.Combine(_root, "missing")));
    }

    // Proves two files written in another order come back sorted by name with their texts, and that a file in a
    // subfolder is left out. These are test texts, not generated ones, so they may be compared directly.
    [Fact]
    public void Read_TwoFilesAndSubfolder_ReturnsFilesSortedWithTexts()
    {
        File.WriteAllText(Path.Combine(_root, "B.cs"), "b");
        File.WriteAllText(Path.Combine(_root, "A.cs"), "a");
        string subfolder = Path.Combine(_root, "Sub");
        Directory.CreateDirectory(subfolder);
        File.WriteAllText(Path.Combine(subfolder, "C.cs"), "c");

        IReadOnlyList<GeneratedFile> files = GeneratedModelFolder.Read(_root);

        string[] expectedNames = ["A.cs", "B.cs"];
        string[] expectedTexts = ["a", "b"];
        Assert.Equal(expectedNames, files.Select(file => file.Name));
        Assert.Equal(expectedTexts, files.Select(file => file.Text));
    }

    // Proves a file written with a UTF-8 byte order mark compares as equal to the same text without one.
    [Fact]
    public void Read_FileWithByteOrderMark_ComparesEqual()
    {
        string text = "a" + LineFeed + "b";
        File.WriteAllText(Path.Combine(_root, "A.cs"), text, new UTF8Encoding(true));

        IReadOnlyList<GeneratedFile> files = GeneratedModelFolder.Read(_root);

        Assert.Empty(GeneratedModelComparison.Compare([new GeneratedFile("A.cs", text)], files));
    }
}
