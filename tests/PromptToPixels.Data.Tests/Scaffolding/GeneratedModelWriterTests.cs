using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Scaffolding;

/// <summary>
/// Tests GeneratedModelWriter.Write against the real file system: the argument checks before anything is created, the
/// exact bytes written, replacing a file, the order of the names, files it did not write, names that differ only in case,
/// subfolders, and a second identical write.
/// </summary>
/// <remarks>
/// Interview angle: a writer that reports instead of deleting. A generated folder can hold a file the scaffolder no
/// longer returns. The writer does not guess whether that file is stale or hand-made: it leaves it alone and names it,
/// and the command turns that into a nonzero exit code. Every test checks the disk afterwards, not only the result. All
/// files go into a folder under the test output folder, named with a new GUID, which is removed in Dispose.
/// </remarks>
public sealed class GeneratedModelWriterTests : IDisposable
{
    // Special characters, built from their numbers so this file stays ASCII and holds no escape sequence.
    private const char LineFeed = (char)10;
    private const char CarriageReturn = (char)13;
    private const char LetterEWithAcute = (char)0x00E9;

    // This instance's folder under the test output folder. Made in the constructor, removed with everything in it in
    // Dispose.
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "generated-model-writer-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates this instance's folder.</summary>
    public GeneratedModelWriterTests()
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

    // A folder inside this instance's folder that does not exist yet, for tests that must show nothing was created.
    private string MissingFolder => Path.Combine(_root, "out");

    // One plain file to write.
    private static GeneratedFile[] OneFile()
    {
        return [new GeneratedFile("A.cs", "a")];
    }

    // The names of the files directly in a folder, in ordinal order.
    private static string[] FileNamesIn(string directory)
    {
        return Directory.EnumerateFiles(directory).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToArray();
    }

    // Proves a null directory is refused with ArgumentNullException naming it.
    [Fact]
    public void Write_NullDirectory_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("directory", () => GeneratedModelWriter.Write(null!, OneFile()));
    }

    // Proves an empty directory, and one of a single space, are refused with exactly ArgumentException naming it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Write_EmptyOrBlankDirectory_ThrowsArgumentException(string directory)
    {
        Assert.Throws<ArgumentException>("directory", () => GeneratedModelWriter.Write(directory, OneFile()));
    }

    // Proves a null list is refused with ArgumentNullException naming it, and that the folder was not created.
    [Fact]
    public void Write_NullFiles_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>("files", () => GeneratedModelWriter.Write(MissingFolder, null!));

        Assert.False(Directory.Exists(MissingFolder), "The folder was created.");
    }

    // Proves an empty list, and a list with a null entry, are refused with exactly ArgumentException naming the list, and
    // that the folder was not created: the null entry comes after a valid file, so the checks run before any write.
    [Theory]
    [InlineData("EmptyList")]
    [InlineData("NullEntry")]
    public void Write_EmptyListOrNullEntry_ThrowsArgumentException(string caseName)
    {
        GeneratedFile[] files = caseName switch
        {
            "EmptyList" => [],
            "NullEntry" => [new GeneratedFile("A.cs", "a"), null!],
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };

        Assert.Throws<ArgumentException>("files", () => GeneratedModelWriter.Write(MissingFolder, files));

        Assert.False(Directory.Exists(MissingFolder), "The folder was created.");
    }

    // Proves two entries with the same name, and two whose names differ only in case, are refused with exactly
    // ArgumentException naming the list, and that the folder was not created.
    [Theory]
    [InlineData("SameName")]
    [InlineData("OtherCase")]
    public void Write_NamesEqualIgnoringCase_ThrowsAndCreatesNothing(string caseName)
    {
        string secondName = caseName switch
        {
            "SameName" => "A.cs",
            "OtherCase" => "a.cs",
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, "Unknown case."),
        };
        GeneratedFile[] files = [new GeneratedFile("A.cs", "first"), new GeneratedFile(secondName, "second")];

        Assert.Throws<ArgumentException>("files", () => GeneratedModelWriter.Write(MissingFolder, files));

        Assert.False(Directory.Exists(MissingFolder), "The folder was created.");
    }

    // Proves a directory two levels below an existing folder is created with its missing parent and receives the file.
    [Fact]
    public void Write_MissingDirectoryTwoLevelsDown_IsCreated()
    {
        string folder = Path.Combine(_root, "nested", "out");

        GeneratedModelWriter.Write(folder, OneFile());

        Assert.True(File.Exists(Path.Combine(folder, "A.cs")), "The file was not written into the new folder.");
    }

    // Proves the bytes on disk are the text in UTF-8 with no byte order mark and with every line ending as given: a
    // carriage return and line feed, a lone line feed, and one letter outside ASCII as two bytes.
    [Fact]
    public void Write_Text_BytesHaveNoMarkAndKeepLineEndings()
    {
        string text = "a" + CarriageReturn + LineFeed + "b" + LineFeed + "c" + LetterEWithAcute;

        GeneratedModelWriter.Write(_root, [new GeneratedFile("A.cs", text)]);

        byte[] expected = [0x61, 0x0D, 0x0A, 0x62, 0x0A, 0x63, 0xC3, 0xA9];
        Assert.Equal(expected, File.ReadAllBytes(Path.Combine(_root, "A.cs")));
    }

    // Proves an existing longer file is replaced: nothing of the old text is left after the shorter new one.
    [Fact]
    public void Write_ExistingLongerFile_IsReplaced()
    {
        string path = Path.Combine(_root, "A.cs");
        File.WriteAllText(path, "an old text that is longer than the new one");

        GeneratedModelWriter.Write(_root, [new GeneratedFile("A.cs", "new")]);

        Assert.Equal("new", File.ReadAllText(path));
    }

    // Proves an empty text gives a file of zero bytes, with no byte order mark.
    [Fact]
    public void Write_EmptyText_GivesEmptyFile()
    {
        GeneratedModelWriter.Write(_root, [new GeneratedFile("Empty.cs", "")]);

        Assert.Empty(File.ReadAllBytes(Path.Combine(_root, "Empty.cs")));
    }

    // Proves the written names come back in ordinal order for a list passed in another order: upper case sorts before
    // lower case.
    [Fact]
    public void Write_FilesInOtherOrder_WrittenInOrdinalOrder()
    {
        GeneratedFile[] files = [new("b.cs", "b"), new("C.cs", "c"), new("A.cs", "a")];

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(_root, files);

        string[] expected = ["A.cs", "C.cs", "b.cs"];
        Assert.Equal(expected, result.Written);
        Assert.Empty(result.NotGenerated);
    }

    // Proves a file that was in the folder before and was not written is named in NotGenerated, and that its bytes are
    // unchanged.
    [Fact]
    public void Write_ExistingOtherFile_IsNotGeneratedAndUnchanged()
    {
        string oldPath = Path.Combine(_root, "Old.cs");
        byte[] oldBytes = [0x6F, 0x6C, 0x64];
        File.WriteAllBytes(oldPath, oldBytes);

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(_root, OneFile());

        string[] expected = ["Old.cs"];
        Assert.Equal(expected, result.NotGenerated);
        Assert.Equal(oldBytes, File.ReadAllBytes(oldPath));
    }

    // Proves two files that were not written come back in ordinal order.
    [Fact]
    public void Write_TwoOtherFiles_NotGeneratedInOrdinalOrder()
    {
        File.WriteAllText(Path.Combine(_root, "Z.cs"), "z");
        File.WriteAllText(Path.Combine(_root, "M.cs"), "m");

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(_root, OneFile());

        string[] expected = ["M.cs", "Z.cs"];
        Assert.Equal(expected, result.NotGenerated);
    }

    // Proves an existing file job.cs is not reported when Job.cs is written: a name that differs from a written one only
    // in case counts as written.
    [Fact]
    public void Write_ExistingNameInOtherCase_IsNotReported()
    {
        File.WriteAllText(Path.Combine(_root, "job.cs"), "old");

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(_root, [new GeneratedFile("Job.cs", "new")]);

        Assert.Empty(result.NotGenerated);
    }

    // Proves a subfolder, and the file in it, are neither reported nor touched.
    [Fact]
    public void Write_Subfolder_IsNotReportedOrTouched()
    {
        string subfolder = Path.Combine(_root, "Sub");
        Directory.CreateDirectory(subfolder);
        string inside = Path.Combine(subfolder, "Inside.cs");
        File.WriteAllText(inside, "inside");

        GeneratedModelWriteResult result = GeneratedModelWriter.Write(_root, OneFile());

        Assert.Empty(result.NotGenerated);
        Assert.Equal("inside", File.ReadAllText(inside));
    }

    // Proves a second identical call leaves the same bytes and reports nothing in NotGenerated, so running the command
    // twice gives no change.
    [Fact]
    public void Write_SecondIdenticalCall_SameBytesNothingReported()
    {
        GeneratedFile[] files = [new("A.cs", "a" + LineFeed), new("B.cs", "b" + CarriageReturn + LineFeed)];
        GeneratedModelWriter.Write(_root, files);
        byte[] firstA = File.ReadAllBytes(Path.Combine(_root, "A.cs"));
        byte[] firstB = File.ReadAllBytes(Path.Combine(_root, "B.cs"));

        GeneratedModelWriteResult second = GeneratedModelWriter.Write(_root, files);

        Assert.Equal(firstA, File.ReadAllBytes(Path.Combine(_root, "A.cs")));
        Assert.Equal(firstB, File.ReadAllBytes(Path.Combine(_root, "B.cs")));
        Assert.Empty(second.NotGenerated);
        string[] expectedFiles = ["A.cs", "B.cs"];
        Assert.Equal(expectedFiles, FileNamesIn(_root));
    }
}
